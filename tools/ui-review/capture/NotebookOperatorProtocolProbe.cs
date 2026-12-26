using System;
using System.IO;
using Newtonsoft.Json;

// Standalone .NET check. Compile beside NotebookOperatorProtocol.cs and the
// game's Newtonsoft.Json.dll. This never loads Unity or starts the player.
static class NotebookOperatorProtocolProbe
{
    const string A = "0123456789abcdef0123456789abcdef";
    const string B = "abcdef0123456789abcdef0123456789";
    static int checks;

    static void Check(bool allowed)
    {
        if (!allowed) throw new Exception("Notebook operator protocol assertion failed");
        checks++;
    }

    static string Request(string fields) { return "{\"frame\":\"" + A + "\"," + fields + "}"; }

    static void Reject(string text, string expected = A)
    {
        try { NotebookOperatorProtocol.Read(text, expected); }
        catch (InvalidDataException) { checks++; return; }
        catch (JsonException) { checks++; return; }
        throw new Exception("Invalid notebook action was accepted");
    }

    static void Main()
    {
        Check(NotebookOperatorProtocol.Read(Request("\"action\":\"press\",\"control\":1"), A).control == 1);
        Check(NotebookOperatorProtocol.Read(Request("\"action\":\"focus\",\"control\":256"), A).control == 256);
        Check(NotebookOperatorProtocol.Read(Request("\"action\":\"type\",\"control\":2,\"text\":\"железная руда\""), A).text == "железная руда");
        foreach (var key in new[] { "enter", "esc", "tab" })
            Check(NotebookOperatorProtocol.Read(Request("\"action\":\"key\",\"control\":2,\"key\":\"" + key + "\""), A).key == key);
        Check(NotebookOperatorProtocol.Read(Request("\"action\":\"scroll\",\"steps\":-6"), A).steps == -6);
        Check(NotebookOperatorProtocol.Read(Request("\"action\":\"wait\",\"seconds\":0"), A).seconds == 0);
        Check(NotebookOperatorProtocol.Read(Request("\"action\":\"close\""), A).action == "close");

        Reject(Request("\"action\":\"press\",\"control\":1"), B);
        Reject(Request("\"action\":\"press\",\"control\":1,\"control\":2"));
        Reject(Request("\"action\":\"press\",\"control\":9999999999999999999999"));
        Reject(Request("\"action\":\"press\",\"control\":0"));
        Reject(Request("\"action\":\"press\",\"control\":true"));
        Reject(Request("\"action\":\"press\",\"control\":\"1\""));
        Reject(Request("\"action\":\"press\",\"control\":{\"id\":1}"));
        Reject(Request("\"action\":\"press\",\"control\":1,\"method\":\"Stop\""));
        Reject(Request("\"action\":\"route\",\"control\":1"));
        Reject(Request("\"action\":\"key\",\"control\":1,\"key\":\"f9\""));
        Reject(Request("\"action\":\"type\",\"control\":1,\"text\":\"path/to/file\""));
        Reject(Request("\"action\":\"type\",\"control\":1,\"text\":\"a\\nb\""));
        Reject(Request("\"action\":\"type\",\"control\":1,\"text\":\"" + new String('x', 101) + "\""));
        Reject(Request("\"action\":\"scroll\",\"steps\":0"));
        Reject(Request("\"action\":\"scroll\",\"steps\":7"));
        Reject(Request("\"action\":\"wait\",\"seconds\":16"));
        Reject(Request("\"action\":\"close\"") + "{}");
        Reject(Request("\"action\":\"close\",\"path\":\"" + new String('x', 2200) + "\""));
        Console.WriteLine("Notebook operator protocol assertions passed: " + checks);
    }
}
