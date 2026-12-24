namespace CandyLoader.Logic;

/// <summary>The police siren of an announcement, computed once instead of shipped as a file. Mono.</summary>
public static class SirenTone
{
    public const int Rate = 44100;
    public const float Seconds = 3.2f;
    private const float Peak = .85f;
    private const double Low = 520, High = 1380, Sweep = 1.5; // one rise and fall, in Hz and seconds

    public static float[] Make()
    {
        int n = (int)(Rate * Seconds);
        var dry = new double[n];
        double near = 0, far = 0; // a second car slightly out of tune makes it uneasy
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / Rate;
            near += Pitch(t) / Rate;
            far += Pitch(t + .11) * 1.012 / Rate;
            dry[i] = Horn(near) + .55 * Horn(far);
        }

        // Two street echoes, then an even level with soft ends: no click at either end.
        var wet = new float[n];
        double max = 0;
        int first = (int)(.137 * Rate), second = (int)(.291 * Rate);
        for (int i = 0; i < n; i++)
        {
            double v = dry[i] + (i >= first ? .34 * dry[i - first] : 0) + (i >= second ? .2 * dry[i - second] : 0);
            double t = (double)i / Rate;
            v *= Math.Min(1, t / .04) * Math.Clamp((Seconds - t) / .7, 0, 1);
            wet[i] = (float)v;
            max = Math.Max(max, Math.Abs(v));
        }
        for (int i = 0; i < n; i++) wet[i] = (float)(wet[i] / max * Peak);
        wet[n - 1] = 0;
        return wet;
    }

    private static double Pitch(double t)
    {
        double u = .5 - .5 * Math.Cos(2 * Math.PI * t / Sweep);
        return Low * Math.Pow(High / Low, u);
    }

    /// <summary>A few odd overtones: the hoarse sound of a horn, all far below half the rate.</summary>
    private static double Horn(double turns)
    {
        double a = 2 * Math.PI * turns;
        return Math.Sin(a) + .36 * Math.Sin(3 * a) + .17 * Math.Sin(5 * a) + .08 * Math.Sin(7 * a);
    }
}
