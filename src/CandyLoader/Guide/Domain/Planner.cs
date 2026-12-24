#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace CandyLoader.Guide.Domain;

/// <summary>
/// Goal, recipes and stock in; ordered steps and one next step out. It keeps nothing: the same input always gives the
/// same plan. Studio/Rehber/plan.js is the approved sketch of it.
/// </summary>
public static class Planner
{
    public static Plan Make(Goal goal, RecipeBook book, Stock stock)
    {
        var need = new Dictionary<string, int> { [goal.Item] = goal.Count };
        var loose = new HashSet<string>();
        var steps = new List<PlanStep>();
        foreach (string item in Line(goal.Item, book))
        {
            var recipe = book.For(item);
            int needed = need.GetValueOrDefault(item), have = stock.Have(item), missing = Math.Max(0, needed - have);
            int ripe = Math.Min(missing, stock.Ripe(item)), coming = Math.Min(missing - ripe, stock.Busy(item));
            int left = missing - ripe - coming, runs = 0, fed = 0, now = 0;
            if (recipe != null && left > 0)
            {
                // Without a known yield one run is all that is certain; everything before it is "at least".
                bool unknown = recipe.Makes is not > 0;
                runs = unknown ? 1 : (left + recipe.Makes!.Value - 1) / recipe.Makes.Value;
                foreach (var u in recipe.Uses)
                {
                    need[u.Item] = need.GetValueOrDefault(u.Item) + runs * u.Count;
                    if (unknown || loose.Contains(item)) loose.Add(u.Item);
                }
                fed = recipe.Uses.Select(u => stock.Have(u.Item) / u.Count).Append(runs).Min();
                int free = stock.Free(recipe.Station);
                now = Math.Min(fed, recipe.Grows ? free : free == 0 ? 0 : recipe.MostPerVisit ?? fed);
            }
            var state = needed == 0 ? StepState.Skip : missing == 0 ? StepState.Done : ripe > 0 ? StepState.Take
                : left == 0 ? StepState.Wait : recipe == null ? StepState.Do
                : stock.Stations(recipe.Station) == 0 ? StepState.Build
                : fed == 0 ? StepState.Later : now > 0 ? StepState.Do
                : stock.FullOf(recipe.Station) != null ? StepState.Clear : StepState.Blocked;
            steps.Add(new PlanStep(item, recipe, state)
            {
                Need = needed, Have = have, Missing = missing, Ripe = ripe, Coming = coming, Left = left,
                Runs = runs, Now = now, AtLeast = loose.Contains(item),
            });
        }

        // Closest to the goal first, except for buying and waiting: there the longest way comes first.
        var next = steps.Find(s => s.State == StepState.Take)
            ?? steps.Find(s => s.State == StepState.Clear || s.State == StepState.Do && s.Recipe != null)
            ?? steps.Find(s => s.State == StepState.Build)
            ?? steps.FindLast(s => s.State == StepState.Do)
            ?? steps.FindLast(s => s.State == StepState.Wait)
            ?? steps.FindLast(s => s.State == StepState.Blocked);
        steps.Reverse();
        return new Plan(goal, steps, next);
    }

    /// <summary>The goal and everything it is made from; an item comes after all that use it.</summary>
    private static IEnumerable<string> Line(string goal, RecipeBook book)
    {
        var far = new Dictionary<string, int>();
        var order = new List<string>();
        void Walk(string item, int depth)
        {
            if (!far.TryGetValue(item, out int known)) order.Add(item);
            else if (known >= depth) return;
            far[item] = depth;
            foreach (var u in book.For(item)?.Uses ?? Array.Empty<Ingredient>()) Walk(u.Item, depth + 1);
        }
        Walk(goal, 0);
        return order.OrderBy(i => far[i]);
    }
}
