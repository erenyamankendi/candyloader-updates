#if CANDY_ART
using CandyLoader.Logic;
using UnityEngine;

namespace CandyLoader;

internal static partial class StudioBoard
{
    private static bool _jackpotReady;

    private static void PrepareJackpot()
    {
        // Warm all three optional textures before play. A missing decoration keeps the standard win effect.
        _jackpotReady = false;
        try
        {
            Art("HoonCrown.png");
            Art("HoonSeven.png");
            Art("HoonFinal.png");
            _jackpotReady = true;
        }
        catch (Exception) { }
    }

    private static bool HasTwenty(PlinkoNet.Result result)
    {
        for (int i = 0; i < result.Count; ++i)
            if (PlinkoNet.Multipliers[result.SlotAt(i)] == 2000) return true;
        return false;
    }

    private static void JackpotEffects(PlinkoNet.Result result, bool landed, double progress, double now)
    {
        // Use the displayed ball clock, never audio compensation. HitTime is unset on a reopened round.
        double age = landed ? now - Timeline.HitTime : 0;
        if (!double.IsFinite(age) || age < 0 || age >= 3.65) return;
        double elapsed = progress * PlinkoRound.Duration(result.Count) + age;
        for (int i = 0; i < (landed ? result.Count : result.Count - 1); ++i)
        {
            double contact = elapsed - PlinkoRound.FallSeconds - i * PlinkoRound.LaunchGapSeconds;
            if (contact < -1e-12 || contact >= .52) continue;
            int slot = result.SlotAt(i);
            if (PlinkoNet.Multipliers[slot] == 2000) EdgeBurst(slot, i, (float)Math.Max(0, contact));
        }
        if (landed && HasTwenty(result)) JackpotTitle((float)age);
    }

    // A compact, inward-facing shower from each actual 20x contact. The multiplier stays readable below.
    private static void EdgeBurst(int slot, int seed, float age)
    {
        float x = 978 + (slot - 6) * 58, side = slot < 6 ? 1 : -1;
        float u = age / .52f;
        var star = Art("Star.png");
        float r = 14 + u * 52;
        GUI.color = new Color(1, .79f, .35f, 1 - u);
        Picture.Draw(Area(x - 77, 674, 154, 60), Art("Impact.png"));
        Picture.Draw(Area(x - r, 704 - r * .28f, 2 * r, r * .56f), Art("Ring.png"));
        for (int i = 0; i < 12; ++i)
        {
            float vx = (i * 47 + seed * 19) % 135 - 42;
            float vy = 153 + (i * 67 + seed * 23) % 123;
            Glow(star, x + side * vx * u, 704 + (151 * u - vy) * u,
                (5 + i % 5) * (1 - .52f * u), i % 3 == 0 ? Ivory : Amber, 1 - u * u);
        }
    }

    private static float Ramp(float value)
    {
        float t = Math.Clamp(value, 0, 1);
        return t * t * (3 - 2 * t);
    }

    private static void JackpotTitle(float t)
    {
        float alpha = 1 - Ramp((t - 2.95f) / .7f);
        var light = Art("Impact.png");
        var star = Art("Star.png");
        // Soft navy backdrop leaves the surrounding controls and landing slots exposed.
        GUI.color = new Color(.035f, .023f, .094f, alpha * .95f);
        Picture.Draw(Area(553, 157, 850, 562), light);
        Picture.Draw(Area(580, 168, 796, 540), light);
        float pulse = 1 - Ramp(t / .44f);
        Glow(light, 978, 418, 260, Amber, alpha * (.23f + .68f * pulse));
        if (t < .64f)
            Glow(Art("Ring.png"), 978, 418, 52 + 191 * MathF.Sqrt(t / .64f), Amber, .87f * (1 - t / .64f));

        // Deterministic fountains peel out behind the lettering, with smaller embers on the downstroke.
        for (int i = 0; i < 26; ++i)
        {
            float u = (t - (i % 3 == 0 ? 1.12f : 0)) / (1.5f + (i * 43 % 95) * .01f);
            if (u < 0 || u >= 1) continue;
            float dx = (217 + (i * 71) % 175) * (1 - (1 - u) * (1 - u) * (1 - u));
            float y = 430 - (1 - u) * u * (171 + i * 79 % 820) + 144 * u * u;
            float r = (4 + i % 9) * (1 - .42f * u);
            float shimmer = alpha * (.72f + .26f * MathF.Sin(25 * t + i)) * (1 - Ramp((u - .61f) / .39f));
            var tint = i % 4 == 0 ? Ivory : Amber;
            Glow(star, 978 - dx, y, r, tint, shimmer);
            Glow(star, 978 + dx, y, r, tint, shimmer);
        }

        Image("HoonCrown.png", 708, 227 - pulse * 24, 540, 102, alpha * Ramp(t / .19f));
        for (int i = 0; i < 3; ++i)
        {
            float x = 841 + i * 137, offset = t - (.32f + i * .23f);
            if (offset <= -.31f) continue;
            float rise = 1 - Ramp(1 + offset / .31f);
            float punch = 1 - Ramp(MathF.Abs(offset) / .15f);
            float size = 1 - .28f * rise + .12f * punch;
            float y = 418 - 74 * rise;
            if (punch > 0) Glow(light, x, 418, 133, Amber, .9f * alpha * punch);
            Image("HoonSeven.png", x - 75 * size, y - 87 * size, 150 * size, 174 * size, alpha * (1 - rise));
            if (punch > 0) Glow(star, x + 46, 366, 41, Ivory, punch * alpha);
        }
        if (t < 1.12f) return;
        float reveal = Ramp((t - 1.12f) / .19f);
        Image("HoonFinal.png", 638, 504 + 19 * (1 - reveal), 680, 110, alpha * reveal);
        if (t < 1.99f)
        {
            float sweep = Ramp((t - 1.12f) / .87f);
            Glow(star, 698 + 560 * sweep, 559, 29, Ivory, .9f * MathF.Sin(MathF.PI * sweep));
        }
    }
}
#endif
