#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace CandyLoader.Guide.Domain;

/// <summary>One open line of an active quest.</summary>
public sealed record QuestLine(string Quest, string Text);

/// <summary>Reads "20x Cocaine" out of a quest. Only the exact name of a product counts; anything else is no suggestion.</summary>
public static class QuestMatch
{
    private static readonly Regex Amount = new(@"(?<!\w)(\d{1,6})\s?x\s+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static Goal? Find(IEnumerable<QuestLine> lines, RecipeBook book)
    {
        // The longest name first: "Cocaine Base" must not read as "Cocaine".
        var items = book.Items.Where(i => i.Name.Length > 0).OrderByDescending(i => i.Name.Length).ToList();
        foreach (var line in lines)
            foreach (Match m in Amount.Matches(line.Text))
            {
                int at = m.Index + m.Length;
                var item = items.Find(i => string.Compare(line.Text, at, i.Name, 0, i.Name.Length, StringComparison.OrdinalIgnoreCase) == 0
                    && (at + i.Name.Length == line.Text.Length || !char.IsLetterOrDigit(line.Text[at + i.Name.Length])));
                if (item != null && book.Goals.Contains(item.Id) && int.TryParse(m.Groups[1].Value, out int count) && Goal.Fits(count))
                    return new Goal(item.Id, count, line.Quest);
            }
        return null;
    }
}
