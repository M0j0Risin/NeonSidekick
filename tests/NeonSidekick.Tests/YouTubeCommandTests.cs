using NeonSidekick.App;
using NeonSidekick.YouTube;

namespace NeonSidekick.Tests;

/// <summary><c>/youtube</c>'s words (2026-10-05): a verb only when what follows fits it, a search otherwise; the completion; its class under a reply.</summary>
public class YouTubeCommandTests
{
    [Theory]
    [InlineData("", YouTubeVerb.Saved, "", null, null)]              // the bare word is the saved list (2026-10-18), as list is
    [InlineData("status", YouTubeVerb.Status, "", null, null)]
    [InlineData("lofi beats", YouTubeVerb.Search, "lofi beats", null, null)]
    [InlineData("close encounters", YouTubeVerb.Search, "close encounters", null, null)]      // a verb that takes nothing, with words after: a search
    [InlineData("pause music", YouTubeVerb.Search, "pause music", null, null)]
    [InlineData("search pause", YouTubeVerb.Search, "pause", null, null)]
    [InlineData("play", YouTubeVerb.Resume, "", null, null)]
    [InlineData("RESUME", YouTubeVerb.Resume, "", null, null)]
    [InlineData("play aqz-KE-bpKQ", YouTubeVerb.Play, "aqz-KE-bpKQ", "aqz-KE-bpKQ", null)]
    [InlineData("play aqz-KE-bpKQ 1:30", YouTubeVerb.Play, "aqz-KE-bpKQ 1:30", "aqz-KE-bpKQ", 90.0)]
    [InlineData("play https://youtu.be/aqz-KE-bpKQ?t=42", YouTubeVerb.Play, "https://youtu.be/aqz-KE-bpKQ?t=42", "aqz-KE-bpKQ", 42.0)]
    [InlineData("play that funky music", YouTubeVerb.Search, "play that funky music", null, null)]
    [InlineData("https://www.youtube.com/watch?v=aqz-KE-bpKQ", YouTubeVerb.Play, "https://www.youtube.com/watch?v=aqz-KE-bpKQ", "aqz-KE-bpKQ", null)]
    [InlineData("aqz-KE-bpKQ", YouTubeVerb.Search, "aqz-KE-bpKQ", null, null)]                // a bare word is words: play takes ids
    [InlineData("pause", YouTubeVerb.Pause, "", null, null)]
    [InlineData("seek 2m", YouTubeVerb.Seek, "2m", null, 120.0)]
    [InlineData("chapters", YouTubeVerb.Chapters, "", null, null)]                            // 2026-12-07: a verb only alone
    [InlineData("chapters lofi", YouTubeVerb.Search, "chapters lofi", null, null)]
    [InlineData("chapter 3", YouTubeVerb.Chapter, "3", null, null)]
    [InlineData("chapter the setup", YouTubeVerb.Chapter, "the setup", null, null)]
    [InlineData("search chapter one", YouTubeVerb.Search, "chapter one", null, null)]
    [InlineData("seek the truth", YouTubeVerb.Search, "seek the truth", null, null)]
    [InlineData("volume 40%", YouTubeVerb.Volume, "40%", null, 40.0)]
    [InlineData("mute", YouTubeVerb.Mute, "", null, null)]
    [InlineData("unmute", YouTubeVerb.Unmute, "", null, null)]
    [InlineData("close", YouTubeVerb.Close, "", null, null)]
    [InlineData("save", YouTubeVerb.Save, "", null, null)]                                       // the saved videos (2026-10-07)
    [InlineData("save https://youtu.be/aqz-KE-bpKQ", YouTubeVerb.Save, "https://youtu.be/aqz-KE-bpKQ", "aqz-KE-bpKQ", null)]
    [InlineData("save aqz-KE-bpKQ", YouTubeVerb.Save, "aqz-KE-bpKQ", "aqz-KE-bpKQ", null)]
    [InlineData("save the whales", YouTubeVerb.Search, "save the whales", null, null)]
    [InlineData("save playlist of the year", YouTubeVerb.Search, "save playlist of the year", null, null)]   // only the word alone saves the list playing (2026-11-08)
    [InlineData("list", YouTubeVerb.Saved, "", null, null)]                                       // saved until 2026-10-08
    [InlineData("list of songs", YouTubeVerb.Search, "list of songs", null, null)]
    [InlineData("list --clear", YouTubeVerb.ClearSaved, "", null, null)]                          // 2026-10-08
    [InlineData("list --CLEAR", YouTubeVerb.ClearSaved, "", null, null)]
    [InlineData("list --clear now", YouTubeVerb.Search, "list --clear now", null, null)]
    [InlineData("saved", YouTubeVerb.Search, "saved", null, null)]                                // the old word: words now
    [InlineData("unsave 2", YouTubeVerb.Unsave, "2", null, null)]
    [InlineData("unsave aqz-KE-bpKQ", YouTubeVerb.Unsave, "aqz-KE-bpKQ", null, null)]
    [InlineData("unsave the date", YouTubeVerb.Search, "unsave the date", null, null)]
    [InlineData("save lofi-hip-hop-radio", YouTubeVerb.Search, "save lofi-hip-hop-radio", null, null)]      // a long word is no playlist id (2026-11-08, the review)
    [InlineData("unsave lofi-hip-hop-radio", YouTubeVerb.Search, "unsave lofi-hip-hop-radio", null, null)]
    [InlineData("play lofi-hip-hop-radio", YouTubeVerb.Search, "play lofi-hip-hop-radio", null, null)]
    [InlineData("next", YouTubeVerb.Next, "", null, null)]                                        // playlists (2026-10-08)
    [InlineData("next level", YouTubeVerb.Search, "next level", null, null)]
    [InlineData("prev", YouTubeVerb.Previous, "", null, null)]
    [InlineData("previous", YouTubeVerb.Previous, "", null, null)]
    [InlineData("entry 4", YouTubeVerb.Entry, "4", null, 4.0)]
    [InlineData("entry level jobs", YouTubeVerb.Search, "entry level jobs", null, null)]
    [InlineData("playlist", YouTubeVerb.Playlist, "", null, null)]
    public void Parse_ReadsAVerb_OnlyWhenWhatFollowsFitsIt(string args, YouTubeVerb verb, string text, string? id, double? number)
    {
        var line = YouTubeCommand.Parse(args);

        Assert.Equal(new YouTubeCommandLine(verb, text, id, number), line);
    }

    /// <summary>
    /// A playlist plays by its link (alone too), its id, or a channel's; an entry after it is 1-based (2026-10-08). A link names an entry only
    /// with its index= (2026-11-08): alone, a saved list resumes where it was left.
    /// </summary>
    [Fact]
    public void Parse_APlaylist_PlaysIt_FromItsPlace()
    {
        const string List = "PLabcdefghijklmnopq";
        Assert.Equal(new YouTubeCommandLine(YouTubeVerb.Play, "https://www.youtube.com/playlist?list=" + List, PlaylistId: List), YouTubeCommand.Parse("https://www.youtube.com/playlist?list=" + List));
        Assert.Equal(0, YouTubeCommand.Parse("https://www.youtube.com/playlist?list=" + List + "&index=1").Entry);   // named: entry 1
        Assert.Equal(2, YouTubeCommand.Parse("youtube.com/watch?list=" + List + "&index=3").Entry);
        Assert.Equal(0, YouTubeCommand.Parse("play " + List + " 1").Entry);
        Assert.Equal(new YouTubeCommandLine(YouTubeVerb.Play, List + " 3", PlaylistId: List, Entry: 2), YouTubeCommand.Parse("play " + List + " 3"));
        Assert.Equal(new YouTubeCommandLine(YouTubeVerb.Play, "youtube.com/watch?v=aqz-KE-bpKQ&list=" + List + "&index=5", PlaylistId: List, Entry: 4), YouTubeCommand.Parse("play youtube.com/watch?v=aqz-KE-bpKQ&list=" + List + "&index=5"));
        Assert.Equal(new YouTubeCommandLine(YouTubeVerb.Play, "youtu.be/aqz-KE-bpKQ?list=" + List + "&t=9", "aqz-KE-bpKQ", 9, PlaylistId: List), YouTubeCommand.Parse("youtu.be/aqz-KE-bpKQ?list=" + List + "&t=9"));
        Assert.Equal("UUSMOQeBJ2RAnuFungnQOxLg", YouTubeCommand.Parse("play UCSMOQeBJ2RAnuFungnQOxLg").PlaylistId);
        Assert.Equal(new YouTubeCommandLine(YouTubeVerb.Playlist, List, PlaylistId: List), YouTubeCommand.Parse("playlist " + List));
        Assert.Null(YouTubeCommand.Parse("play aqz-KE-bpKQ").PlaylistId);                           // a video id stays a video
        Assert.Equal(YouTubeVerb.Search, YouTubeCommand.Parse("playlist of the year").Verb);
    }

    /// <summary>A search's switches (2026-10-08), after search or leading the line, before its words; their values checked later.</summary>
    [Fact]
    public void Parse_TheSearchSwitches()
    {
        var line = YouTubeCommand.Parse("search --playlists --order date --since week --region gb --lang en --safe strict lofi beats");
        Assert.Equal((YouTubeVerb.Search, "lofi beats"), (line.Verb, line.Text));
        Assert.Equal(new YouTubeSearchChoices(Kind: "playlist", Order: "date", Since: "week", Region: "gb", Language: "en", SafeSearch: "strict"), line.Choices);
        Assert.Equal(new YouTubeSearchChoices(Kind: "channel", Length: "long", Live: true, Captions: true), YouTubeCommand.Parse("--channels --length long --live --captions blender").Choices);
        Assert.Null(YouTubeCommand.Parse("search lofi --live").Choices);                            // a switch after the words is a word
        Assert.Equal("lofi --live", YouTubeCommand.Parse("search lofi --live").Text);
        Assert.Equal(YouTubeText.UnknownSwitch("--loud"), YouTubeCommand.Parse("search --loud x").Error);
        Assert.Equal(YouTubeText.CommandUsage, YouTubeCommand.Parse("search --live").Error);       // no words
        Assert.Equal(YouTubeText.CommandUsage, YouTubeCommand.Parse("search x --order").Error is null ? YouTubeText.CommandUsage : "");
        Assert.Equal(YouTubeText.CommandUsage, YouTubeCommand.Parse("--order").Error);              // a value switch without its value
        Assert.All(YouTubeCommand.Switches, s => Assert.Contains(s.Switch, YouTubeText.SearchSwitchesNote));
    }

    [Fact]
    public void Complete_OffersTheSwitches_AndTheirWords()
    {
        Assert.Equal(YouTubeCommand.Switches.Count, YouTubeCommand.Complete("search -").Count);
        Assert.Equal(["search --order"], YouTubeCommand.Complete("search --or").Select(c => c.Text));
        Assert.Equal(["search --order date"], YouTubeCommand.Complete("search --order d").Select(c => c.Text));
        Assert.Equal(["--live --lang", "--live --length"], YouTubeCommand.Complete("--live --l").Select(c => c.Text).Order());   // each switch once (2026-12-23, #3)
        Assert.Equal(YouTubeSearchFilters.SafeSearches.Count, YouTubeCommand.Complete("search --safe ").Count);
        Assert.Empty(YouTubeCommand.Complete("search lofi"));
        Assert.Empty(YouTubeCommand.Complete("search --region "));                                  // a code is free
    }

    [Theory]
    [InlineData("search")]
    [InlineData("seek")]
    [InlineData("volume")]
    [InlineData("entry")]
    [InlineData("chapter")]
    [InlineData("entry 0")]
    [InlineData("volume 140")]
    [InlineData("unsave")]
    public void Parse_AVerbWithoutItsArgument_IsTheUsage(string args)
    {
        Assert.Equal(new YouTubeCommandLine(YouTubeVerb.Unknown, Error: YouTubeText.CommandUsage), YouTubeCommand.Parse(args));
    }

    [Fact]
    public void Complete_OffersTheVerbs_OnlyForTheFirstWord()
    {
        Assert.Equal(["pause", "play", "playlist", "previous"], YouTubeCommand.Complete("p").Select(c => c.Text).Order());
        Assert.Equal(YouTubeCommand.Words.Count, YouTubeCommand.Complete("").Count);
        Assert.Empty(YouTubeCommand.Complete("lofi b"));
        Assert.Equal(["save", "list"], YouTubeCommand.Complete("").Take(2).Select(c => c.Text));   // first (2026-10-08, the user's ask)
    }

    /// <summary>After <c>list</c> the one switch, <c>--clear</c> (2026-10-08); after any other verb, nothing.</summary>
    [Fact]
    public void Complete_OffersClear_AfterList()
    {
        Assert.Equal(["list --clear"], YouTubeCommand.Complete("list ").Select(c => c.Text));
        Assert.Equal(["list --clear"], YouTubeCommand.Complete("list --c").Select(c => c.Text));
        Assert.Empty(YouTubeCommand.Complete("list --clear"));   // complete: the list closes
        Assert.Empty(YouTubeCommand.Complete("list b"));
        Assert.Empty(YouTubeCommand.Complete("saved "));
        Assert.Equal(["save playlist"], YouTubeCommand.Complete("save ").Select(c => c.Text));   // 2026-11-08: the playlist playing
        Assert.Equal(["save playlist"], YouTubeCommand.Complete("save pl").Select(c => c.Text));
        Assert.Empty(YouTubeCommand.Complete("save x"));
    }

    /// <summary>The saved videos (2026-10-27, the completion survey): <c>unsave &lt;n&gt;</c> by number and <c>play &lt;id&gt;</c>, each noted by the title, else the id.</summary>
    /// <summary>Saved playlists (2026-11-08): <c>save &lt;playlist&gt;</c>, <c>save playlist</c> for the one playing, and <c>unsave</c> by a list's id or link.</summary>
    [Fact]
    public void Parse_SavesAndUnsavesAPlaylist()
    {
        const string List = "PLabcdefghijklmnopq";
        Assert.Equal(new YouTubeCommandLine(YouTubeVerb.Save, "playlist", PlaylistId: Llm.Tools.YouTubeSaveTool.Current), YouTubeCommand.Parse("save playlist"));
        Assert.Equal(new YouTubeCommandLine(YouTubeVerb.Save, "PLAYLIST", PlaylistId: Llm.Tools.YouTubeSaveTool.Current), YouTubeCommand.Parse("save PLAYLIST"));
        Assert.Equal(new YouTubeCommandLine(YouTubeVerb.Save, List, PlaylistId: List), YouTubeCommand.Parse("save " + List));
        Assert.Equal(new YouTubeCommandLine(YouTubeVerb.Save, "https://www.youtube.com/playlist?list=" + List, PlaylistId: List), YouTubeCommand.Parse("save https://www.youtube.com/playlist?list=" + List));
        Assert.Equal("UUSMOQeBJ2RAnuFungnQOxLg", YouTubeCommand.Parse("save UCSMOQeBJ2RAnuFungnQOxLg").PlaylistId);   // a channel: its uploads
        Assert.Equal(new YouTubeCommandLine(YouTubeVerb.Save, "youtu.be/aqz-KE-bpKQ?list=" + List, "aqz-KE-bpKQ"), YouTubeCommand.Parse("save youtu.be/aqz-KE-bpKQ?list=" + List));   // a watch link saves its video
        Assert.Equal(new YouTubeCommandLine(YouTubeVerb.Unsave, List), YouTubeCommand.Parse("unsave " + List));
        Assert.Equal(YouTubeVerb.Unsave, YouTubeCommand.Parse("unsave https://www.youtube.com/playlist?list=" + List).Verb);
    }

    [Fact]
    public void Complete_OffersTheSavedVideos_ForUnsaveAndPlay()
    {
        IReadOnlyList<YouTubeSaved> Saved() => [new() { Id = "dQw4w9WgXcQ", Title = "Never" }, new() { Id = "jfKfPfyJRdk" }];

        Assert.Equal([new UI.CompletionItem("unsave 1", "Never"), new UI.CompletionItem("unsave 2", "jfKfPfyJRdk")], YouTubeCommand.Complete("unsave ", Saved));
        Assert.Equal([new UI.CompletionItem("play dQw4w9WgXcQ", "Never")], YouTubeCommand.Complete("play d", Saved));
        Assert.Equal(["list --clear"], YouTubeCommand.Complete("list ", Saved).Select(c => c.Text));   // the rest as before
        Assert.Equal(YouTubeCommand.Words.Count, YouTubeCommand.Complete("", Saved).Count);

        // A saved playlist's id after play (2026-11-08): named alone, it resumes.
        IReadOnlyList<YouTubeSaved> Lists() => [new() { Id = "PLabcdefghijklmnopq", Playlist = true, Title = "The list" }];
        Assert.Equal([new UI.CompletionItem("play PLabcdefghijklmnopq", "The list")], YouTubeCommand.Complete("play P", Lists));
    }

    [Fact]
    public void TheCommand_IsRegistered_AndRunsOnThePaneUnderAReply()
    {
        Assert.Equal((SlashCommand.YouTube, "pause"), SlashCommands.Parse("/youtube pause"));
        Assert.True(SlashCommands.TakesArgument(SlashCommand.YouTube));
        Assert.Contains("/youtube", SlashCommands.Words);
        Assert.Contains(SlashCommands.HelpEntries, e => e.Command == "/youtube" && e.Summary == YouTubeText.HelpSummary);
        Assert.Equal(MidTurnClass.Pane, ChatScreen.MidTurnPolicy(SlashCommand.YouTube, "big buck bunny"));
        Assert.Equal(MidTurnClass.Pane, ChatScreen.MidTurnPolicy(SlashCommand.YouTube, ""));
    }
}
