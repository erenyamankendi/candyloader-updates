#nullable enable
using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using CandyUpdater.Logic;

namespace CandyUpdater;

/// <summary>Files under one web address. It sends nothing about the player or the computer.</summary>
public sealed class HttpFeed : IFeed, IDisposable
{
    private static readonly TimeSpan Short = TimeSpan.FromSeconds(6), Stall = TimeSpan.FromSeconds(15), Longest = TimeSpan.FromMinutes(5);

    private readonly Uri _root;
    private readonly HttpClient _http = new(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(4), UseCookies = false })
    {
        Timeout = Timeout.InfiniteTimeSpan, // each call has its own
    };

    public HttpFeed(string root)
    {
        _root = new Uri(root.EndsWith('/') ? root : root + "/");
        if (_root.Scheme != Uri.UriSchemeHttps && !_root.IsLoopback) throw new ArgumentException("https");
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("CandyUpdater");
    }

    public void Dispose() => _http.Dispose();

    public byte[] Get(string name, int most)
    {
        using var to = new MemoryStream();
        Copy(name, to, most, Short, Short, null);
        return to.ToArray();
    }

    public void Download(string name, Stream to, long size, Action<long> progress) => Copy(name, to, size, Stall, Longest, progress);

    // On a pool thread: nothing may wait for the game's own thread, which is the one waiting here.
    private void Copy(string name, Stream to, long most, TimeSpan stall, TimeSpan longest, Action<long>? progress) => Task.Run(async () =>
    {
        using var stop = new CancellationTokenSource(longest);
        using var quiet = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
        quiet.CancelAfter(stall);
        using var answer = await _http.GetAsync(new Uri(_root, name), HttpCompletionOption.ResponseHeadersRead, quiet.Token).ConfigureAwait(false);
        answer.EnsureSuccessStatusCode();
        using var from = await answer.Content.ReadAsStreamAsync(quiet.Token).ConfigureAwait(false);
        var buffer = new byte[81920];
        long done = 0;
        while (true)
        {
            quiet.CancelAfter(stall);
            int n = await from.ReadAsync(buffer, quiet.Token).ConfigureAwait(false);
            if (n == 0) return;
            if ((done += n) > most) throw new InvalidDataException();
            await to.WriteAsync(buffer.AsMemory(0, n), quiet.Token).ConfigureAwait(false);
            progress?.Invoke(done);
        }
    }).GetAwaiter().GetResult();
}
