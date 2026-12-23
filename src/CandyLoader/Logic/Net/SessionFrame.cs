using System;

namespace CandyLoader.Logic.Net;

/// <summary>Refresh connection identities before dispatch. A queued reply on a slow frame
/// must reach its session before that frame can expire the corresponding wait.</summary>
internal sealed class SessionFrame
{
    private const double PollInterval = 0.25;
    private double _nextPoll;

    public void Tick(double now, Action<double> refresh, Action<double> drain, Action<double> deadlines)
    {
        bool due = now >= _nextPoll;
        if (due)
        {
            _nextPoll = now + PollInterval;
            refresh(now);
        }
        drain(now);
        if (due) deadlines(now);
    }
}
