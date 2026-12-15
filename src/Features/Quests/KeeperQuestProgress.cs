using System.Collections.Generic;
using System.Linq;

// Preparation describes current holdings, not a past hand-in.
public static class KeeperQuestProgress
{
    public sealed class Step
    {
        public int number; public string status;
    }
    public sealed class Result
    {
        public int currentStep; public Step[] steps;
    }
    public static Result GerryKey(IDictionary<string, int> backpack, IEnumerable<string> completedTasks)
    {
        int bronzeBeer, riverSand;
        backpack.TryGetValue("cup_beer:1", out bronzeBeer);
        backpack.TryGetValue("sand_river", out riverSand);
        return Preparation(new[] { bronzeBeer >= 1, riverSand >= 1 }, completedTasks.Contains("dlc_souls_s1"));
    }
    public static Result Preparation(IEnumerable<bool> holdings, bool taskComplete)
    {
        var ready = holdings.ToArray();
        int missing = System.Array.FindIndex(ready, value => !value);
        var result = new Result
        {
            currentStep = taskComplete ? 0 : missing < 0 ? ready.Length + 1 : missing + 1,
            steps = Enumerable.Range(1, ready.Length + 1).Select(n => new Step { number = n }).ToArray()
        };
        for (int i = 0; i < result.steps.Length; i++)
            result.steps[i].status = taskComplete ? "complete" : i < ready.Length && ready[i] ? "prepared"
                : result.currentStep == i + 1 ? "current" : "pending";
        return result;
    }
}
