using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using KeeperAssistantMod.Features.Goals;

public static class BudgetReplayTests
{
    sealed class Example
    {
        public int[][] inputs { get; set; }
        public long[][] expected { get; set; }
    }

    public static void Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--replay")
        {
            var inputs = JsonConvert.DeserializeObject<int[][]>(Console.In.ReadToEnd());
            Console.WriteLine(JsonConvert.SerializeObject(MaterialBudget.Replay(inputs)));
            return;
        }
        var repo = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
        while (repo != null && !File.Exists(Path.Combine(repo.FullName, "Sources.props"))) repo = repo.Parent;
        var examples = Directory.GetFiles(Path.Combine(repo.FullName, "tests", "fixtures"), "budget-*.json");
        if (examples.Length == 0) throw new Exception("Missing budget fixtures");
        foreach (var path in examples)
        {
            var fixture = JsonConvert.DeserializeObject<Example>(File.ReadAllText(path));
            var actual = MaterialBudget.Replay(fixture.inputs);
            if (actual.Length != fixture.expected.Length)
                throw new Exception(Path.GetFileName(path) + ": expected " + fixture.expected.Length + " lines, got " + actual.Length);
            for (int i = 0; i < actual.Length; i++)
                if (!actual[i].SequenceEqual(fixture.expected[i]))
                    throw new Exception(Path.GetFileName(path) + " line " + (i + 1) + ": expected " +
                        JsonConvert.SerializeObject(fixture.expected[i]) + ", got " + JsonConvert.SerializeObject(actual[i]));
        }
        Console.WriteLine("Budget replay fixtures passed: " + examples.Length);
    }
}
