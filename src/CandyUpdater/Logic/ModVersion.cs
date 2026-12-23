#nullable enable
using System;
using System.Text.RegularExpressions;

namespace CandyUpdater.Logic;

/// <summary>Versions like 0.1.1-fixlab.14, compared by their numbers. What cannot be read is older than everything.</summary>
public static class ModVersion
{
    private static readonly Regex Shape = new(@"^(\d{1,9})\.(\d{1,9})\.(\d{1,9})(?:-[a-z]+\.(\d{1,9}))?(?:\+.*)?$", RegexOptions.CultureInvariant);

    public static bool Valid(string? version) => version != null && Shape.IsMatch(version);

    public static int Compare(string? a, string? b)
    {
        var x = Parts(a);
        var y = Parts(b);
        for (int i = 0; i < x.Length; i++)
            if (x[i] != y[i]) return x[i] < y[i] ? -1 : 1;
        return 0;
    }

    private static int[] Parts(string? version)
    {
        var m = Shape.Match(version ?? "");
        if (!m.Success) return new[] { -1, -1, -1, -1 };
        int Part(int i) => int.Parse(m.Groups[i].Value);
        // Without a tag it is the finished version, which comes after all its fixlabs.
        return new[] { Part(1), Part(2), Part(3), m.Groups[4].Success ? Part(4) : int.MaxValue };
    }
}
