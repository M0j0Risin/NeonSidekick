using NeonSidekick.Diagnostics;

namespace NeonSidekick.Viewer;

// ── The driven page's log (2026-12-23, the drive plan's Item #10) ──

/// <summary>
/// <see cref="BrowserRecord"/> fed from DevTools: three domains on with the drive, off at its end. The commands go out in order, so everything a page
/// opened after them does is heard. Bodies stay the browser's, read one at a time when asked for, and it lets them go when recording stops.
/// </summary>
internal sealed unsafe partial class BrowserWindowThread
{
    // What the browser may hold of the bodies: 40 MB in all, 8 MB each (its own caps are 100 and more).
    private const string NetworkParameters = """{"maxTotalBufferSize":40000000,"maxResourceBufferSize":8000000}""";

    private readonly BrowserRecord _record = new(TimeProvider.System);
    private List<BrowserMessage>? _uncaught;
    private bool _recordHeard;

    private void StartRecord()
    {
        if (_host is not { IsCreated: true } host)
        {
            return;   // the window's first page, made with the drive already on: OnHostReady comes back here
        }

        if (!_recordHeard)
        {
            _recordHeard = true;
            foreach (string name in BrowserRecord.Events)
            {
                if (!host.ListenDevTools(name, json => _record.Take(name, json)))
                {
                    DiagnosticLog.Info(Web.BrowserControlText.Category, "The page's log can't be read: " + name + " isn't there.");
                }
            }

            host.ListenDevTools("Runtime.exceptionThrown", json =>
            {
                if (_uncaught is { Count: < BrowserRecord.MostMessages } found && _record.Uncaught(json) is { } message)
                {
                    found.Add(message);
                }
            });
        }

        _record.Start();
        host.CallDevTools("Network.enable", NetworkParameters, static (_, _) => { });
        host.CallDevTools("Log.enable", "{}", (_, _) => _record.Listening("Log"));
        host.CallDevTools("Console.enable", "{}", (_, _) => _record.Listening("Console"));
        host.CallDevTools("Page.getFrameTree", "{}", (hr, json) =>
        {
            if (hr >= 0 && TryReadFrame(json, out string frame, out string loader))
            {
                _record.At(frame, loader);
            }
        });
    }

    private void StopRecord()
    {
        _record.Stop();
        if (_host is { IsCreated: true } host)
        {
            foreach (string domain in (string[])["Network.disable", "Log.disable", "Console.disable"])
            {
                host.CallDevTools(domain, "{}", static (_, _) => { });
            }
        }
    }

    /// <summary>
    /// The page's log (<see cref="IBrowserDriver.RecordAsync"/>). With <paramref name="uncaught"/>, <c>Runtime</c> is turned on and off at once, which
    /// repeats the errors the page never caught; null when the page didn't answer.
    /// </summary>
    public Task<BrowserRecordView?> DriveRecordAsync(bool uncaught)
    {
        var done = new TaskCompletionSource<BrowserRecordView?>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!Post(() =>
        {
            if (_drive is null || _host is not { IsCreated: true } host || !host.CallDevTools("Page.getFrameTree", "{}", (hr, json) =>
            {
                if (hr < 0 || !TryReadFrame(json, out _, out string loader))
                {
                    done.TrySetResult(null);
                    return;
                }

                if (!uncaught)
                {
                    done.TrySetResult(_record.View(loader));
                    return;
                }

                var found = new List<BrowserMessage>();
                _uncaught = found;
                host.CallDevTools("Runtime.enable", "{}", static (_, _) => { });
                if (!host.CallDevTools("Runtime.disable", "{}", (_, _) =>
                {
                    _uncaught = null;
                    done.TrySetResult(_record.View(loader, found));
                }))
                {
                    _uncaught = null;
                    done.TrySetResult(_record.View(loader));
                }
            }))
            {
                done.TrySetResult(null);
            }
        }))
        {
            done.TrySetResult(null);
        }

        return done.Task;
    }

    /// <summary>A recorded request's body (<see cref="IBrowserDriver.BodyAsync"/>); null when the page didn't answer.</summary>
    public Task<BrowserBody?> DriveBodyAsync(int request)
    {
        var done = new TaskCompletionSource<BrowserBody?>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!Post(() =>
        {
            if (_drive is null || _host is not { IsCreated: true } host || !host.CallDevTools("Page.getFrameTree", "{}", (hr, json) =>
            {
                if (hr < 0 || !TryReadFrame(json, out _, out string loader))
                {
                    done.TrySetResult(null);
                    return;
                }

                var (id, shown, miss) = _record.Body(loader, request);
                if (id is null)
                {
                    done.TrySetResult(BrowserBody.None(miss, shown));
                    return;
                }

                if (!host.CallDevTools("Network.getResponseBody", BrowserRemote.Json(w => w.WriteString("requestId", id)), (hr2, body) =>
                    done.TrySetResult(hr2 >= 0 && BrowserRecord.ReadBody(body) is { } read
                        ? new BrowserBody(shown, read.Text, read.Cut, BrowserBodyMiss.None)
                        : BrowserBody.None(BrowserBodyMiss.Gone, shown))))
                {
                    done.TrySetResult(null);
                }
            }))
            {
                done.TrySetResult(null);
            }
        }))
        {
            done.TrySetResult(null);
        }

        return done.Task;
    }
}
