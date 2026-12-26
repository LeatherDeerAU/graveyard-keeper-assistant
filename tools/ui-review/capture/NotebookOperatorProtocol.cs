using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

sealed class NotebookOperatorCommand
{
    public string frame, action, text, key;
    public int control, steps, seconds;
}

static class NotebookOperatorProtocol
{
    public const int MaxBytes = 2048;
    public const int MaxControls = 256;
    public const int MaxTextLength = 100;
    static readonly Regex FrameId = new Regex(@"\A[0-9a-f]{32}\z", RegexOptions.CultureInvariant);

    public static NotebookOperatorCommand Read(string json, string frameId)
    {
        if (Encoding.UTF8.GetByteCount(json) > MaxBytes) throw new InvalidDataException("Command is too large");
        JObject obj;
        using (var reader = new JsonTextReader(new StringReader(json)))
        {
            reader.MaxDepth = 2;
            reader.DateParseHandling = DateParseHandling.None;
            obj = ReadObject(reader);
        }
        var command = new NotebookOperatorCommand { frame = ReadString(obj, "frame"), action = ReadString(obj, "action") };
        if (!FrameId.IsMatch(command.frame) || command.frame != frameId) throw new InvalidDataException("Frame is stale");
        switch (command.action)
        {
            case "press": case "focus":
                Fields(obj, "control");
                command.control = ReadInt(obj, "control", 1, MaxControls);
                break;
            case "type":
                Fields(obj, "control", "text");
                command.control = ReadInt(obj, "control", 1, MaxControls);
                command.text = ReadString(obj, "text");
                if (!ValidText(command.text)) throw new InvalidDataException("Invalid text field value");
                break;
            case "scroll":
                Fields(obj, "steps");
                command.steps = ReadInt(obj, "steps", -6, 6);
                if (command.steps == 0) throw new InvalidDataException("Scroll steps cannot be zero");
                break;
            case "key":
                Fields(obj, "control", "key");
                command.control = ReadInt(obj, "control", 1, MaxControls);
                command.key = ReadString(obj, "key");
                if (command.key != "enter" && command.key != "esc" && command.key != "tab")
                    throw new InvalidDataException("Unknown local IMGUI key");
                break;
            case "wait":
                Fields(obj, "seconds");
                command.seconds = ReadInt(obj, "seconds", 0, 15);
                break;
            case "close":
                Fields(obj);
                break;
            default:
                throw new InvalidDataException("Unknown operator action");
        }
        return command;
    }

    // A flat object with unique exact keys. Do not retain nested input or echo a
    // malformed request to the audit. Json.NET can otherwise accept duplicates.
    static JObject ReadObject(JsonTextReader reader)
    {
        var obj = new JObject();
        if (!reader.Read() || reader.TokenType != JsonToken.StartObject) throw new InvalidDataException("Expected a command object");
        while (reader.Read() && reader.TokenType == JsonToken.PropertyName)
        {
            var name = (string)reader.Value;
            if (obj.Property(name) != null || !reader.Read() ||
                reader.TokenType != JsonToken.String && reader.TokenType != JsonToken.Integer)
                throw new InvalidDataException("Expected unique command keys and scalar values");
            obj.Add(name, new JValue(reader.Value));
        }
        if (reader.TokenType != JsonToken.EndObject || reader.Read()) throw new InvalidDataException("Unexpected command content");
        return obj;
    }

    static void Fields(JObject obj, params string[] fields)
    {
        if (obj.Count != fields.Length + 2 || fields.Any(field => obj.Property(field) == null))
            throw new InvalidDataException("Unexpected command fields");
    }

    static string ReadString(JObject obj, string field)
    {
        var token = obj[field];
        if (token == null || token.Type != JTokenType.String) throw new InvalidDataException("Expected a command string");
        return (string)token;
    }

    static int ReadInt(JObject obj, string field, int min, int max)
    {
        var token = obj[field];
        int value;
        if (token == null || token.Type != JTokenType.Integer ||
            !Int32.TryParse(token.ToString(Formatting.None), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value) ||
            value < min || value > max) throw new InvalidDataException("Command number is out of range");
        return value;
    }

    public static bool ValidText(string text)
    {
        if (text.Length > MaxTextLength) return false;
        const string punctuation = " -_.,?!:;()'+×";
        return text.All(c => Char.IsLetterOrDigit(c) || punctuation.IndexOf(c) >= 0 ||
            Char.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark || Char.GetUnicodeCategory(c) == UnicodeCategory.SpacingCombiningMark);
    }
}
