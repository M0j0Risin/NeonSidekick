using NeonSidekick.App;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

public class MessageQueueTests
{
    /// <summary>A queued line: its label and the line the live row handed back.</summary>
    private static QueuedMessage Line(string text) =>
        new(text, new SubmittedLine(text, text, [], text));

    private static IEnumerable<string> Labels(MessageQueue queue) => queue.Snapshot().Select(m => m.Label);

    [Fact]
    public void Enqueue_TryDequeue_IsFifo_AndCountFollows()
    {
        var queue = new MessageQueue();
        Assert.Equal(0, queue.Count);
        Assert.False(queue.TryDequeue(out _));

        var one = Line("one");
        queue.Enqueue(one);
        queue.Enqueue(Line("two"));
        Assert.Equal(2, queue.Count);
        Assert.Equal(new[] { "one", "two" }, Labels(queue));

        Assert.True(queue.TryDequeue(out var first));
        Assert.Same(one.Line, first.Line);
        Assert.Equal("one", first.Line.Text);   // the line rides along
        Assert.True(queue.TryDequeue(out var second));
        Assert.Equal("two", second.Label);
        Assert.False(queue.TryDequeue(out _));
        Assert.Equal(0, queue.Count);
    }

    [Fact]
    public void Remove_TakesTheMessageItNames_WhateverMovedOrReadsAlike()
    {
        // The last-10 review of 2026-12-26 (#89): photos sent without a word share a label, so a ✕ on an older view took another one out.
        var queue = new MessageQueue();
        queue.Enqueue(Line("[🖼️ #1]"));
        queue.Enqueue(Line("[🖼️ #1]"));
        queue.Enqueue(Line("three"));
        long second = queue.Snapshot()[1].Id;
        long third = queue.Snapshot()[2].Id;
        Assert.True(queue.TryDequeue(out _));

        Assert.True(queue.Remove(second, out var removed));
        Assert.Equal("[🖼️ #1]", removed.Label);
        Assert.False(queue.Remove(second, out _));     // gone already, though a row stands in its place
        Assert.False(queue.Remove(0, out _));
        Assert.Equal(new[] { "three" }, Labels(queue));
        Assert.Equal(third, queue.Snapshot()[0].Id);
    }

    [Fact]
    public void TryTake_LeavesTheOnesSkipped_AndStopsWhenTold()
    {
        // The same review (#2, #20): what a bot chat takes under Queue mode manual.
        var queue = new MessageQueue();
        queue.Enqueue(Line("before"));
        long mark = queue.Added;
        QueueTake Judge(QueuedMessage m) => m.Id <= mark ? QueueTake.Skip : m.Label == "stop here" ? QueueTake.Stop : QueueTake.Take;
        Assert.False(queue.TryTake(Judge, out _));
        queue.Enqueue(Line("since"));
        queue.Enqueue(Line("stop here"));
        queue.Enqueue(Line("behind"));

        Assert.True(queue.TryTake(Judge, out var taken));
        Assert.Equal("since", taken.Label);
        Assert.False(queue.TryTake(Judge, out _));
        Assert.Equal(new[] { "before", "stop here", "behind" }, Labels(queue));
    }

    [Fact]
    public void Replace_KeepsThePlaceAndTheNumber_AndHandsNothingBack()
    {
        // 2027-01-01, the user's ask: a queued message edited before it is sent.
        var queue = new MessageQueue { GivenUp = (_, _) => Assert.Fail("handed back") };
        queue.Enqueue(Line("one"));
        queue.Enqueue(Line("two"));
        long id = queue.Snapshot()[0].Id;
        long version = queue.Version;

        Assert.True(queue.Replace(id, Line("uno")));

        Assert.Equal(["uno", "two"], Labels(queue));
        Assert.Equal(id, queue.Snapshot()[0].Id);
        Assert.Equal(2, queue.Added);   // no new message: a loop that counts them runs on
        Assert.NotEqual(version, queue.Version);
        Assert.True(queue.TryDequeue(out _));
        Assert.False(queue.Replace(id, Line("gone")));
        Assert.Equal(["two"], Labels(queue));
        Assert.Equal("Edited queued message: \"uno\"", MessageQueue.EditedLogLine("uno"));
        Assert.Equal("Moved queued message to 2: \"uno\"", MessageQueue.MovedLogLine(2, "uno"));
    }

    [Theory]
    [InlineData(0, 1, "two one three")]
    [InlineData(2, -1, "one three two")]
    [InlineData(2, int.MinValue, "three one two")]
    [InlineData(0, int.MaxValue, "two three one")]
    [InlineData(0, -1, "one two three")]
    public void Move_PutsTheMessageInItsNewPlace_HeldAtTheEnds(int at, int delta, string order)
    {
        var queue = new MessageQueue();
        queue.Enqueue(Line("one"));
        queue.Enqueue(Line("two"));
        queue.Enqueue(Line("three"));

        Assert.True(queue.Move(queue.Snapshot()[at].Id, delta));

        Assert.Equal(order, string.Join(' ', Labels(queue)));
        Assert.False(queue.Move(99, 1));
    }

    [Fact]
    public void Clear_HandsTheMessagesBack_TheNewestFirst_OrNotAtAll()
    {
        var queue = new MessageQueue();
        List<(string, bool)> back = [];
        queue.GivenUp = (line, attachments) => back.Add((line.Text, attachments));
        queue.Enqueue(Line("one"));
        queue.Enqueue(Line("two"));
        queue.Clear(giveBack: false);
        queue.Enqueue(Line("private"));
        queue.Clear(giveBack: null);

        Assert.Equal([("two", false), ("one", false)], back);
    }

    [Fact]
    public void Clear_DropsEverything_ResetsTheHold_AndReportsTheCount()
    {
        var queue = new MessageQueue();
        Assert.Equal(0, queue.Clear());

        queue.Enqueue(Line("one"));
        queue.Enqueue(Line("two"));
        queue.Held = true;
        Assert.True(queue.Held);

        Assert.Equal(2, queue.Clear());
        Assert.Equal(0, queue.Count);
        Assert.False(queue.Held);

        // /queue clear's (2026-10-19, the code review): the hold stays, so the page's lines held after a cancel stay held.
        queue.Enqueue(Line("three"));
        queue.Held = true;
        Assert.Equal(1, queue.Clear(keepHold: true));
        Assert.True(queue.Held);
    }

    [Fact]
    public void Snapshot_IsACopy()
    {
        var queue = new MessageQueue();
        queue.Enqueue(Line("one"));
        var snapshot = queue.Snapshot();
        queue.Enqueue(Line("two"));
        Assert.Single(snapshot);
        Assert.Equal(2, queue.Count);
    }
    [Fact]
    public void EnqueueDequeueRemoveClear_EachLogAtDebug()
    {
        var queue = new MessageQueue();
        var lines = new List<NeonSidekick.Diagnostics.DiagnosticEvent>();
        Action<NeonSidekick.Diagnostics.DiagnosticEvent> capture = e => { if (e.Category == MessageQueue.Category && (e.Message.Contains("queue", StringComparison.OrdinalIgnoreCase) || e.Message.Contains("message", StringComparison.Ordinal))) lines.Add(e); };
        NeonSidekick.Diagnostics.DiagnosticLog.Emitted += capture;
        try
        {
            queue.Enqueue(Line("one"));
            queue.Enqueue(Line("two"));
            queue.Enqueue(Line("three"));
            queue.TryDequeue(out _);
            queue.Remove(queue.Snapshot()[1].Id, out _);
            queue.Clear();
            queue.Clear();   // empty: nothing said
        }
        finally
        {
            NeonSidekick.Diagnostics.DiagnosticLog.Emitted -= capture;
        }

        Assert.Equal(
            ["Queued message 1: \"one\"", "Queued message 2: \"two\"", "Queued message 3: \"three\"", "Dequeued message: \"one\" (2 waiting)", "Removed queued message: \"three\"", "Queue dropped (1 message)"],
            lines.Select(e => e.Message));
        Assert.All(lines, e => Assert.Equal(NeonSidekick.Diagnostics.DiagnosticLevel.Debug, e.Level));
        Assert.Equal("Queue dropped (2 messages)", MessageQueue.DroppedLogLine(2));
        Assert.Equal("Queue dropped 1 sent message waiting for the reply's end", MessageQueue.DroppedSentLogLine(1));   // 2026-12-14
        Assert.Equal("Queue dropped 2 sent messages waiting for the reply's end", MessageQueue.DroppedSentLogLine(2));
    }

    [Fact]
    public void Added_CountsEveryMessageEverQueued()
    {
        // 2026-10-20, a review: what tells a Ralph loop a line was typed during it, whatever was waiting before.
        var queue = new MessageQueue();
        queue.Enqueue(Line("a"));
        long before = queue.Added;
        Assert.True(queue.TryDequeue(out _));
        Assert.Equal(before, queue.Added);
        queue.Enqueue(Line("b"));
        Assert.Equal(before + 1, queue.Added);
    }
}
