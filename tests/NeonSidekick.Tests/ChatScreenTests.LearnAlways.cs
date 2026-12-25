using System.Net;
using NeonSidekick.App;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Settings;
using NeonSidekick.Skills;
using NeonSidekick.Tests.Fakes;
using NeonSidekick.UI;
using NeonSidekick.WebUi;

namespace NeonSidekick.Tests;

/// <summary>
/// The reflection's ask can stop asking (2026-12-23, the user's ask): <i>Always allow new skills</i> or <i>Always allow edits</i>, under Keep on
/// the PC and between Keep and Discard on the page, keeps the write, takes its kind out of <i>Reflection › Confirm mode</i> and says so above the
/// <c>learned</c> line; a write of that kind that was already on its way lands unasked, one of the other kind still asks, and another
/// profile's reflection is never offered the row.
/// </summary>
public partial class ChatScreenTests
{
    /// <summary>A description-only update, which the reflection's guard lets through with no <c>load_skill</c> before it.</summary>
    private static Dictionary<string, object?> UpdateDescriptionArgs(string name) => new()
    {
        [SkillEditorTool.ActionArgument] = SkillEditorTool.UpdateAction,
        [SkillEditorTool.NameArgument] = name,
        [SkillEditorTool.DescriptionArgument] = "Checks the clock better.",
    };

    private void UseLearnAsk(string mode)
    {
        _settings.Update(d => { d.TtsOutput = false; d.ReflectionConfirmMode = mode; });
        _console.Profile.Height = 40;
        _geometry = new ScreenGeometry(() => null);   // the pane, so the reflection can ask
    }

    private static string AskTitle(SkillChangeKind kind, string name) =>
        ChatScreen.LearnAskTitle(new SkillProposal(kind, kind == SkillChangeKind.New ? SkillEditorTool.CreateAction : SkillEditorTool.UpdateAction, name));

    private bool SkillWritten(string name) => File.Exists(Path.Combine(ProfileSkills, name, SkillCatalog.FileName));

    [Theory]
    [InlineData(SkillChangeKind.New, false)]
    [InlineData(SkillChangeKind.Edit, false)]
    [InlineData(SkillChangeKind.New, true)]
    [InlineData(SkillChangeKind.Edit, true)]
    public async Task LearnAsk_AlwaysAllow_KeepsTheWrite_SavesTheMode_AndSaysSoAboveLearned(SkillChangeKind kind, bool fromPage)
    {
        UseLearnAsk("all");
        bool create = kind == SkillChangeKind.New;
        if (!create)
        {
            PutSkill(ProfileSkills, "clock-check");
        }

        _chat.EnqueueText("Hello.");
        _chat.Enqueue(FakeChatClient.Call("r1", SkillEditorTool.ToolName, create ? CreateSkillArgs("clock-check") : UpdateDescriptionArgs("clock-check")));
        string title = AskTitle(kind, "clock-check");
        string learned = "(🧠 learned: " + (create ? "created" : "updated") + " skill 'clock-check'";
        var input = Scripted();
        int step = 0;
        input.OnWait = () =>
        {
            switch (step)
            {
                case 0: step++; PushLine(input, "hi"); break;
                case 1: step++; PushLine(input, "/learn keep it"); break;
                case 2:
                    if (fromPage ? Web.Asks.OpenAsks() is [{ Spec.Kind: "learn" }, ..] : Output.Contains(title, StringComparison.Ordinal))
                    {
                        step++;
                        if (fromPage)
                        {
                            Web.Answer(new WebAnswerRequest { AskId = Web.Asks.OpenAsks()[0].Id, Choice = "always" }, IPAddress.Loopback);
                        }
                        else
                        {
                            input.Push(Keys.Down, Keys.Enter);
                        }
                    }

                    break;
                case 3:
                    if (_session.Learning is { IsCompleted: true } && Output.Contains(learned, StringComparison.Ordinal))
                    {
                        step++;
                        PushLine(input, "/exit");
                    }

                    break;
            }
        };

        string output = await RunAsync();

        var left = create ? ReflectionConfirmScope.Edit : ReflectionConfirmScope.New;
        Assert.Equal(create ? "edit" : "new", _settings.Current.ReflectionConfirmMode);
        string notice = ChatScreen.LearnAlwaysNotice(left);
        Assert.Equal(1, CountOf(output, notice));
        Assert.True(output.IndexOf(notice, StringComparison.Ordinal) < output.IndexOf(learned, StringComparison.Ordinal), output);
        Assert.Contains(create ? "Checks the clock five times." : "Checks the clock better.", File.ReadAllText(Path.Combine(ProfileSkills, "clock-check", SkillCatalog.FileName)), StringComparison.Ordinal);
        if (!fromPage)
        {
            Assert.Contains(ChatScreen.LearnAlwaysLabel(kind) + "  " + ChatScreen.LearnAlwaysNote(ReflectionConfirmScope.All, kind), output);
        }

        Assert.Empty(Web.Asks.OpenAsks());
    }

    /// <summary>
    /// A cancel that lands while an Always is being saved comes too late (2026-12-25, the review's #20: the mode was saved and the write it was given
    /// for dropped, said as nothing written): the first to act has the ask.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LearnAsk_ACancelWhileAnAlwaysIsSaved_ComesTooLate(bool fromPage)
    {
        UseLearnAsk("all");
        _chat.EnqueueText("Hello.");
        _chat.Enqueue(FakeChatClient.Call("r1", SkillEditorTool.ToolName, CreateSkillArgs("clock-check")));
        _settings.Changed += now =>
        {
            if (now.ReflectionConfirmMode == "edit")
            {
                _session.CancelLearning();
            }
        };
        string title = AskTitle(SkillChangeKind.New, "clock-check");
        var input = Scripted();
        int step = 0;
        input.OnWait = () =>
        {
            switch (step)
            {
                case 0: step++; PushLine(input, "hi"); break;
                case 1: step++; PushLine(input, "/learn keep it"); break;
                case 2 when fromPage ? Web.Asks.OpenAsks() is [{ Spec.Kind: "learn" }, ..] : Output.Contains(title, StringComparison.Ordinal):
                    step++;
                    if (fromPage)
                    {
                        Web.Answer(new WebAnswerRequest { AskId = Web.Asks.OpenAsks()[0].Id, Choice = "always" }, IPAddress.Loopback);
                    }
                    else
                    {
                        input.Push(Keys.Down, Keys.Enter);
                    }

                    break;
                case 3 when _session.Learning is { IsCompleted: true } && Output.Contains(ChatScreen.LearnAlwaysNotice(ReflectionConfirmScope.Edit), StringComparison.Ordinal):
                    step++;
                    PushLine(input, "/exit");
                    break;
            }
        };

        string output = await RunAsync();

        Assert.Equal("edit", _settings.Current.ReflectionConfirmMode);
        Assert.DoesNotContain(ChatScreen.LearnAskWithdrawnNotice, output);
        Assert.True(SkillWritten("clock-check"));
    }

    /// <summary>
    /// One reflection may ask twice, a response's calls each running: after an Always on the first new skill the second lands unasked, and an
    /// edit in the same response still asks.
    /// </summary>
    [Fact]
    public async Task LearnAsk_AfterAnAlways_TheSameResponsesNextNewSkill_IsNotAsked_AnEditIs()
    {
        UseLearnAsk("all");
        PutSkill(ProfileSkills, "clock-check");
        _chat.EnqueueText("Hello.");
        _chat.Enqueue(
            FakeChatClient.Call("r1", SkillEditorTool.ToolName, CreateSkillArgs("one")),
            FakeChatClient.Call("r2", SkillEditorTool.ToolName, CreateSkillArgs("two")),
            FakeChatClient.Call("r3", SkillEditorTool.ToolName, UpdateDescriptionArgs("clock-check")));
        var input = Scripted();
        int step = 0;
        input.OnWait = () =>
        {
            switch (step)
            {
                case 0: step++; PushLine(input, "hi"); break;
                case 1: step++; PushLine(input, "/learn keep them"); break;
                case 2:
                    if (Output.Contains(AskTitle(SkillChangeKind.New, "one"), StringComparison.Ordinal))
                    {
                        step++;
                        input.Push(Keys.Down, Keys.Enter);   // Always allow new skills
                    }

                    break;
                case 3:
                    if (Output.Contains(AskTitle(SkillChangeKind.Edit, "clock-check"), StringComparison.Ordinal))
                    {
                        step++;
                        Assert.True(SkillWritten("two"));
                        input.Push(Keys.Escape);             // Discard the edit
                    }

                    break;
                case 4:
                    if (_session.Learning is { IsCompleted: true })
                    {
                        step++;
                        PushLine(input, "/exit");
                    }

                    break;
            }
        };

        string output = await RunAsync();

        Assert.True(SkillWritten("one"));
        Assert.DoesNotContain(AskTitle(SkillChangeKind.New, "two"), output);
        Assert.DoesNotContain("Checks the clock better.", File.ReadAllText(Path.Combine(ProfileSkills, "clock-check", SkillCatalog.FileName)), StringComparison.Ordinal);
        Assert.Equal("edit", _settings.Current.ReflectionConfirmMode);
    }

    /// <summary>A second <c>/learn</c> decided under the old mode and waiting in the slot: its new skill lands unasked once the first was answered Always.</summary>
    [Fact]
    public async Task LearnAsk_AfterAnAlways_AReflectionWaitingInTheSlot_IsNotAsked()
    {
        UseLearnAsk("new");
        _chat.EnqueueText("Hello.");
        _chat.Enqueue(FakeChatClient.Call("r1", SkillEditorTool.ToolName, CreateSkillArgs("one")));   // request 1, held until the second waits
        _chat.Enqueue(FakeChatClient.Call("r2", SkillEditorTool.ToolName, CreateSkillArgs("two")));
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        HoldRequest(1, gate);
        var input = Scripted();
        int step = 0;
        input.OnWait = () =>
        {
            switch (step)
            {
                case 0: step++; PushLine(input, "hi"); break;
                case 1: step++; PushLine(input, "/learn the first"); break;
                case 2: step++; WaitForRequests(2); PushLine(input, "/learn the second"); break;
                case 3:
                    if (Output.Contains(ChatScreen.LearnQueuedNotice, StringComparison.Ordinal))
                    {
                        step++;
                        gate.SetResult();
                    }

                    break;
                case 4:
                    if (Output.Contains(AskTitle(SkillChangeKind.New, "one"), StringComparison.Ordinal))
                    {
                        step++;
                        input.Push(Keys.Down, Keys.Enter);   // Always allow new skills
                    }

                    break;
                case 5:
                    if (Output.Contains("(🧠 learned: created skill 'two'", StringComparison.Ordinal))
                    {
                        step++;
                        PushLine(input, "/exit");
                    }

                    break;
            }
        };

        string output = await RunAsync();

        Assert.True(SkillWritten("one") && SkillWritten("two"));
        Assert.DoesNotContain(AskTitle(SkillChangeKind.New, "two"), output);
        Assert.Contains(ChatScreen.LearnAlwaysNotice(ReflectionConfirmScope.None), output);
        Assert.Equal("none", _settings.Current.ReflectionConfirmMode);
    }

    /// <summary>
    /// A reflection that waited in the slot across a profile switch still writes to the profile it was decided in, so its ask has the three
    /// rows alone, on the pane and the page, and the loaded profile's mode neither answers for it nor changes.
    /// </summary>
    [Fact]
    public async Task LearnAsk_AnotherProfilesReflection_OffersNoAlways_AndLeavesTheLoadedProfilesMode()
    {
        UseLearnAsk("all");
        string skills = ProfileSkills;
        var other = AppSettings.Copy(_settings.Current);
        other.ReflectionConfirmMode = "none";   // the loaded profile never asks: the decision's own mode still does
        Profiles.Create(_dir, "work", other);
        _chat.EnqueueText("Hello.");
        _chat.Enqueue(FakeChatClient.Call("r1", SkillEditorTool.ToolName, CreateSkillArgs("one")));   // request 1, held; the switch cancels it
        _chat.Enqueue(FakeChatClient.Call("r2", SkillEditorTool.ToolName, CreateSkillArgs("two")));
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        HoldRequest(1, gate);
        WebAskSpec? seen = null;
        var input = Scripted();
        int step = 0;
        input.OnWait = () =>
        {
            switch (step)
            {
                case 0: step++; PushLine(input, "hi"); break;
                case 1: step++; PushLine(input, "/learn the first"); break;
                case 2: step++; WaitForRequests(2); PushLine(input, "/learn the second"); break;
                case 3:
                    if (Output.Contains(ChatScreen.LearnQueuedNotice, StringComparison.Ordinal))
                    {
                        step++;
                        PushLine(input, "/profile work");
                    }

                    break;
                case 4:
                    if (_settings.ProfileName == "work" && !gate.Task.IsCompleted)
                    {
                        gate.SetResult();   // only now: let go before the switch, the first would ask
                    }

                    if (Output.Contains(AskTitle(SkillChangeKind.New, "two"), StringComparison.Ordinal))
                    {
                        step++;
                        seen = Web.Asks.OpenAsks()[0].Spec;
                        input.Push(Keys.Enter);   // Keep
                    }

                    break;
                case 5:
                    if (Output.Contains("(🧠 learned: created skill 'two'", StringComparison.Ordinal))
                    {
                        step++;
                        PushLine(input, "/exit");
                    }

                    break;
            }
        };

        string output = await RunAsync();

        Assert.Equal("work", _settings.ProfileName);
        Assert.Equal(["keep", "discard"], seen!.Choices.Select(c => c.Id));
        Assert.True(File.Exists(Path.Combine(skills, "two", SkillCatalog.FileName)));
        string asked = output[output.IndexOf(AskTitle(SkillChangeKind.New, "two"), StringComparison.Ordinal)..];
        Assert.DoesNotContain("Always allow", asked);
        Assert.Equal("none", _settings.Current.ReflectionConfirmMode);
    }
}
