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

    /// <summary>The last-10 review of 2026-12-27, #1: a connected page gets nothing of the old profile's either, the text as its uploads.</summary>
    [Fact]
    public void ALineHandedBack_AfterTheUploadsWereForgotten_ReachesNoConnectedPage()
    {
        using var subscription = _session.Events.Subscribe(PageA, "loadAAAAAAAAAAAAAAAAAA");
        var sent = Held(PageA);
        _session.Send(new WebSendRequest { Text = "the old profile's", Page = PageA, Attachments = [sent.Id] }, null);
        _session.ForgetAttachments();
        Drain(subscription);

        Assert.Equal(1, _session.DropLines());
        Assert.DoesNotContain(Drain(subscription), e => e.Name is "dropped" or "withdrawn" or "chips");
        _session.Dropped("this one's own", epoch: _session.AttachEpoch);
        Assert.Contains(Drain(subscription), e => e.Name == "dropped");
    }

    /// <summary>#9: several messages dropped at once put their photos back in the order their texts read, ahead of what the page holds.</summary>
    [Fact]
    public void LinesDroppedTogether_PutTheirUploadsBack_InTheirTextsOrder()
    {
        string[] first = [Held(PageA).Id, Held(PageA).Id];
        _session.Send(new WebSendRequest { Text = "what are these?", Page = PageA, Attachments = [.. first] }, null);
        string second = Held(PageA).Id;
        _session.Send(new WebSendRequest { Text = "and this?", Page = PageA, Attachments = [second] }, null);
        string unsent = Held(PageA).Id;

        _session.DropLines();

        Assert.Equal([.. first, second, unsent], _session.ChipsOf(PageA).Select(c => c.Id));
    }

    /// <summary>#9: past the cap an upload never sent goes first, then the oldest message's, wherever they stand in the row.</summary>
    [Fact]
    public void LinesDroppedTogether_PastTheCap_KeepTheNewestMessages()
    {
        List<string> Sent(string text, int count)
        {
            List<string> ids = [.. Enumerable.Range(0, count).Select(_ => Held(PageA).Id)];
            _session.Send(new WebSendRequest { Text = text, Page = PageA, Attachments = [.. ids] }, null);
            return ids;
        }

        var one = Sent("one", 2);
        var two = Sent("two", 2);
        var three = Sent("three", 1);
        Held(PageA);

        _session.DropLines();

        Assert.Equal([one[1], .. two, .. three], _session.ChipsOf(PageA).Select(c => c.Id));
    }

    /// <summary>#4: what a listen heard, canceled in the last moment before it is queued (a private conversation's end), never joins what waits.</summary>
    [Fact]
    public void HeardWords_OfAListenCanceledMeanwhile_AreNotQueued()
    {
        using var canceled = new CancellationTokenSource();
        string held = Held(PageA).Id;
        _session.JoinsPcQueue = (_, _) =>
        {
            canceled.Cancel();
            return true;
        };
        var request = new WebSendRequest { Id = "heard-1", Text = "a private word", AsText = true, Page = PageA, Attachments = [held] };

        Assert.Equal(new WebReply(WebOutcome.Refused, null), _session.Send(request, null, spoken: true, canceled.Token));
        Assert.Empty(_session.Waiting);
        Assert.Equal([held], _session.ChipsOf(PageA).Select(c => c.Id));

        Assert.Equal(WebOutcome.Ok, _session.Send(request, null).Outcome);
        Assert.Equal(["a private word"], _session.Waiting);
    }

    /// <summary>#28: the lines named are taken from wherever they wait, in order; the rest keep their places.</summary>
    [Fact]
    public void LinesNamed_AreTakenFromWhereverTheyStand()
    {
        foreach (string text in (string[])["/one", "two", "/three", "four"])
        {
            _session.Send(new WebSendRequest { Text = text, AsText = true }, null);
        }

        var named = _session.KeysOf(l => l.Text[0] != '/');
        List<string> taken = [];
        while (_session.TryTakeLine(out var line, named))
        {
            taken.Add(line.Text);
        }

        Assert.Equal(["two", "four"], taken);
        Assert.Equal(["/one", "/three"], _session.Waiting);
    }
}
