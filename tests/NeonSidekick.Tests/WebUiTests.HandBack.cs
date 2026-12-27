using System.Net;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// The last-10 review of 2026-12-26 on the session: a line handed back while no page is connected is kept for the next one (#16), never past the epoch it
/// was sent under; the newest goes first (#7).
/// </summary>
public partial class WebUiTests
{
    [Fact]
    public void ALineHandedBack_WithNoPageConnected_IsInTheNextSnapshot_Once_TheNewestFirst()
    {
        _session.Send(new WebSendRequest { Text = "one" }, null);
        _session.Send(new WebSendRequest { Text = "two" }, null);

        Assert.Equal(2, _session.DropLines());
        _session.Withdrawn("three");
        _session.TakenBack("four");

        Assert.Equal(["two", "one", "three", "four"], _session.Snapshot().Drafts);
        Assert.Null(_session.Snapshot().Drafts);
    }

    [Fact]
    public void ALineHandedBack_AfterTheUploadsWereForgotten_IsNotKept()
    {
        _session.Dropped("held");
        _session.Send(new WebSendRequest { Text = "the old profile's" }, null);
        _session.ForgetAttachments();   // a profile switch, or a private conversation's end

        Assert.Equal(1, _session.DropLines());
        Assert.Null(_session.Snapshot().Drafts);
    }

    [Fact]
    public void ALineHandedBack_ToAConnectedPage_IsNotKeptAsWell()
    {
        using var subscription = _session.Events.Subscribe();
        _session.Dropped("one");

        Assert.Contains(Drain(subscription), e => e.Name == "dropped");
        Assert.Null(_session.Snapshot().Drafts);
    }
}
