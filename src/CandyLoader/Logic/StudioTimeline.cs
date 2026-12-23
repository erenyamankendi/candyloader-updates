namespace CandyLoader.Logic;

/// <summary>Presentation only. Consumes the round already decided by the host. Never sends game commands.</summary>
internal sealed class StudioTimeline
{
    private static readonly string[] Pegs = { "peg1","peg2","peg4","peg3","peg2","peg1","peg4","peg2","peg3","peg1","peg2","peg4" };
    private Guid _id;
    private int _lastPin;
    private bool _landed;
    private bool _impactPlayed;
    private double _audioOffset;
    private int _variation;
    // Local compensation only. The interval between launches is 180 ms, longer than the maximum lead.
    private static int _leadMs;
    internal static int LeadMs
    {
        get => _leadMs;
        set => _leadMs = Math.Clamp(value, 0, 150);
    }
    public PlinkoNet.Result? Last { get; private set; }
    public double HitTime { get; private set; } = double.NegativeInfinity;

    public void Reset(PlinkoNet.Result? resting = null)
    {
        _id = resting?.RoundId ?? Guid.Empty;
        _landed = _impactPlayed = resting != null;
        _audioOffset = 0;
        Last = resting;
        HitTime = double.NegativeInfinity;
        _lastPin = _variation = 0;
    }

    public void Advance(PlinkoNet.Result? result, bool landed, double progress, double clock,
        Action<string, float> play)
    {
        if (result == null || result.RoundId == Guid.Empty) return;
        if (_id != result.RoundId)
        {
            _id = result.RoundId;
            _landed = _impactPlayed = false;
            _audioOffset = LeadMs / (1000d * PlinkoRound.Duration(result.Count));
            _lastPin = 0;
            HitTime = double.NegativeInfinity;
            if (!landed && PlinkoRound.BallProgress(AudioProgress(progress), 0, result.Count) < 1.0 / (PlinkoNet.Rows + 1))
                play("launch", 0);
        }
        if (_landed) return;
        if (landed)
        {
            _landed = true;
            Last = result;
            HitTime = clock;
            _variation = (_variation + 3) % Pegs.Length;
            if (!_impactPlayed) play("land", (result.SlotAt(result.Count - 1) - 6) / 18f);
            if (result.TotalWin > result.TotalBet) play("lift", 0);
            return;
        }

        // A centered impact carries no information about the final slot. Only a real landing
        // advances Last, timestamps the visual effects and allows the positive-net chord.
        if (_impactPlayed) return;
        double audio = AudioProgress(progress);
        if (_audioOffset > 0 && audio >= 1)
        {
            _impactPlayed = true;
            play("land", 0);
            return;
        }

        // One musical line follows the leading ball, then the intermediate arrivals.
        // A late frame may skip contacts, never stack the whole batch's sounds.
        double first = PlinkoRound.BallProgress(audio, 0, result.Count);
        int pin = Math.Clamp((int)(first * (PlinkoNet.Rows + 1)), 0, PlinkoNet.Rows);
        for (int i = 0; i < result.Count - 1 && PlinkoRound.BallProgress(audio, i, result.Count) >= 1; i++)
            pin++;
        if (pin <= _lastPin) return;
        _lastPin = pin;
        int arrival = pin - PlinkoNet.Rows - 1;
        double x = arrival < 0 ? PinX(result.Path, pin)
            : PlinkoRound.BallProgress(progress, arrival, result.Count) < 1 ? 0
            : result.SlotAt(arrival) - PlinkoNet.Rows / 2;
        play(Pegs[(pin - 1 + _variation) % Pegs.Length], (float)x / 18f);
    }

    // Compensate only rounding at the contact boundary. A zero lead keeps the original clock.
    private double AudioProgress(double progress) => _audioOffset == 0 ? progress : progress + _audioOffset + 1e-12;

    public static double PinX(string path, int pin)
    {
        double x = 0;
        for (int k = 0; k < pin - 1; k++) x += path[k] == 'R' ? .5 : -.5;
        return x;
    }

    public static (float X, float Y) Marble(string path, double progress)
    {
        PlinkoRound.BallAt(path, progress, out double x, out double y);
        return (978 + (float)x * 58, 263 + (float)y * 38 - 19 + 4 * Math.Clamp((float)y - 11, 0, 1));
    }
}
