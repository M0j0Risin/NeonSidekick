using NeonSidekick.App;
using NeonSidekick.Shell;

namespace NeonSidekick.Tests;

public class SlashCommandsTests
{
    [Theory]
    [InlineData("/help", SlashCommand.Help)]
    [InlineData("/HELP", SlashCommand.Help)]
    [InlineData("  /clear  ", SlashCommand.Clear)]
    [InlineData("/new", SlashCommand.New)]
    [InlineData("/NEW", SlashCommand.New)]
    [InlineData("  /new  ", SlashCommand.New)]
    [InlineData("/splash", SlashCommand.Splash)]   // 2026-09-19
    [InlineData("/SPLASH", SlashCommand.Splash)]
    [InlineData("/server", SlashCommand.Server)]
    [InlineData("/SERVER", SlashCommand.Server)]
    [InlineData("/model", SlashCommand.Model)]
    [InlineData("/reasoning", SlashCommand.Reasoning)]
    [InlineData("/REASONING", SlashCommand.Reasoning)]
    [InlineData("/settings", SlashCommand.Settings)]
    [InlineData("//", SlashCommand.Settings)]
    [InlineData("/loop", SlashCommand.Loop)]     // 2026-09-21
    [InlineData("/LOOP", SlashCommand.Loop)]
    [InlineData("/expand", SlashCommand.Expand)]       // later on 2026-09-22
    [InlineData("/COLLAPSE", SlashCommand.Collapse)]
    [InlineData("/tts", SlashCommand.Tts)]
    [InlineData("/stt", SlashCommand.Voice)]
    [InlineData("/remember", SlashCommand.Unknown)]   // folded into /memory remember on 2026-11-20
    [InlineData("/memory", SlashCommand.Memory)]
    [InlineData("/MEMORY", SlashCommand.Memory)]
    [InlineData("/clear history", SlashCommand.MsgClear)]
    [InlineData("/keycheck", SlashCommand.KeyCheck)]   // 2026-10-04
    [InlineData("/sys", SlashCommand.Unknown)]   // the name from 2026-09-21 (/sysprompt before) until 2026-12-12, when it folded into /usage, no alias
    [InlineData("/SYS", SlashCommand.Unknown)]
    [InlineData("/bench", SlashCommand.Bench)]   // 2026-09-28 as /test; /bench since 2026-11-26
    [InlineData("/test", SlashCommand.Unknown)]   // became /bench on 2026-11-26, no alias
    [InlineData("/window", SlashCommand.Window)]
    [InlineData("/tangent", SlashCommand.Tangent)]
    [InlineData("/sessions", SlashCommand.Session)]   // the plural since later on 2026-09-21
    [InlineData("/SESSIONS", SlashCommand.Session)]
    [InlineData("/usage", SlashCommand.Usage)]
    [InlineData("/perfbar", SlashCommand.Perf)]
    [InlineData("/toolbar", SlashCommand.Toolbar)]   // later on 2026-09-30
    [InlineData("/about", SlashCommand.About)]
    [InlineData("/ABOUT", SlashCommand.About)]
    [InlineData("/skills", SlashCommand.Skills)]
    [InlineData("/tools", SlashCommand.Tools)]
    [InlineData("/TOOLS", SlashCommand.Tools)]
    [InlineData("/mcp", SlashCommand.Mcp)]
    [InlineData("/MCP", SlashCommand.Mcp)]
    [InlineData("/compact", SlashCommand.Compact)]
    [InlineData("/COMPACT", SlashCommand.Compact)]
    [InlineData("/Usage", SlashCommand.Usage)]
    [InlineData("/profile", SlashCommand.Profile)]
    [InlineData("/timer", SlashCommand.Timer)]
    [InlineData("/TIMER", SlashCommand.Timer)]
    [InlineData("/cwd", SlashCommand.Cwd)]
    [InlineData("/tree", SlashCommand.Tree)]
    [InlineData("/TREE", SlashCommand.Tree)]
    [InlineData("/explore", SlashCommand.Explore)]
    [InlineData("/open", SlashCommand.Open)]
    [InlineData("/browse", SlashCommand.Unknown)]   // merged into /tree (2026-12-05), no alias
    [InlineData("/delete", SlashCommand.Delete)]
    [InlineData("/EXPLORE", SlashCommand.Explore)]
    [InlineData("/terminal", SlashCommand.Terminal)]   // 2026-10-03
    [InlineData("/TERMINAL", SlashCommand.Terminal)]
    [InlineData("/shortcut", SlashCommand.Shortcut)]   // 2026-10-07
    [InlineData("/SHORTCUT", SlashCommand.Shortcut)]
    [InlineData("/read", SlashCommand.Read)]
    [InlineData("/READ", SlashCommand.Read)]
    [InlineData("/view", SlashCommand.View)]
    [InlineData("/VIEW", SlashCommand.View)]
    [InlineData("/echo", SlashCommand.Echo)]
    [InlineData("/ECHO", SlashCommand.Echo)]
    [InlineData("/CWD", SlashCommand.Cwd)]
    [InlineData("/copy", SlashCommand.Copy)]
    [InlineData("/COPY", SlashCommand.Copy)]
    [InlineData("/draft", SlashCommand.Draft)]
    [InlineData("/gituser", SlashCommand.GitUser)]
    [InlineData("/GITUSER", SlashCommand.GitUser)]
    [InlineData("/DRAFT", SlashCommand.Draft)]
    [InlineData("/exit", SlashCommand.Exit)]
    public void Parse_KnownWords(string line, SlashCommand expected)
    {
        var (command, args) = SlashCommands.Parse(line);
        Assert.Equal(expected, command);
        Assert.Equal("", args);
    }

    [Fact]
    public void ExpandAndCollapse_TakeNothing_ToolsTakesAGroup()
    {
        // Later on 2026-09-22 (the user's ask): /tools expand | collapse became the root /expand and /collapse. /tools takes a
        // word again since 2026-10-03 (/tools <group>, the toolbar's tool switches): the handler judges it, expand its usage error.
        Assert.Equal((SlashCommand.Overloaded, "now"), SlashCommands.Parse("/expand now"));
        Assert.Equal((SlashCommand.Overloaded, "all"), SlashCommands.Parse("/collapse all"));
        Assert.Equal((SlashCommand.Tools, "expand"), SlashCommands.Parse("/tools expand"));
        Assert.Equal((SlashCommand.Tools, "web"), SlashCommands.Parse("/tools web"));
    }

    /// <summary>
    /// <c>/usage sessions …</c> is <c>/sessions …</c> at the parser (2026-12-04, the /sessions picker folded into /usage): every reader of
    /// Parse (the idle line, the mid-turn policy, the Web UI, headless) treats the two alike; a longer word is no fold.
    /// </summary>
    [Fact]
    public void Parse_UsageSessions_IsSessions()
    {
        Assert.Equal((SlashCommand.Session, ""), SlashCommands.Parse("/usage sessions"));
        Assert.Equal((SlashCommand.Session, "here"), SlashCommands.Parse("/usage SESSIONS here"));
        Assert.Equal((SlashCommand.Session, "purge 12"), SlashCommands.Parse("/USAGE sessions purge 12"));
        Assert.Equal((SlashCommand.Usage, "sessionsx"), SlashCommands.Parse("/usage sessionsx"));
        Assert.Equal((SlashCommand.Usage, "bench"), SlashCommands.Parse("/usage bench"));
    }

    [Fact]
    public void Parse_SkillsTakesTheRestOfTheLine_TheHandlerJudgesIt()
    {
        // /skill <name> [message] loaded a skill from 2026-09-16 until later on 2026-09-18 (the user's
        // call: the #-mention covers it); a bare /skills is the pane (the plural since 2026-09-19, beside /tools;
        // /skill from later on 2026-09-18 until then, unknown now). Anything after it was Overloaded until
        // 2026-09-21, when /skills edit <name> came, and is again since 2026-09-23, when the scope page's edit row took its place.
        Assert.Equal((SlashCommand.Skills, ""), SlashCommands.Parse("/skills"));
        Assert.Equal((SlashCommand.Skills, ""), SlashCommands.Parse("  /SKILLS  "));
        // Since 2026-09-26 the argument is the handler's again: /skills add <source> installed until 2026-12-06; new and purge now, any other word the usage error.
        Assert.Equal((SlashCommand.Skills, "new code-review --global"), SlashCommands.Parse("/skills new code-review --global"));
        Assert.Equal((SlashCommand.Skills, "haiku write one about rain"), SlashCommands.Parse("/SKILLS  haiku write one about rain "));
        Assert.Equal((SlashCommand.Skills, "list"), SlashCommands.Parse("/skills list"));   // /skill list was the pane for part of 2026-09-18
        Assert.Equal((SlashCommand.Loop, "3 hi there"), SlashCommands.Parse("/loop 3 hi there"));   // 2026-09-21: the count and the message are the handler's
        Assert.Equal((SlashCommand.Loop, ""), SlashCommands.Parse("/loop"));
    }

    [Fact]
    public void Parse_MemoryTakesTheRestOfTheLine()
    {
        // 2026-09-22: forget that morning, then copy <profile> [overwrite] — the grammar /memcopy had, folded in; the words are the handler's to judge.
        Assert.Equal((SlashCommand.Memory, ""), SlashCommands.Parse("/memory"));
        Assert.Equal((SlashCommand.Memory, "forget"), SlashCommands.Parse("/memory  forget "));
        Assert.Equal((SlashCommand.Memory, "copy work"), SlashCommands.Parse("/memory copy work"));
        Assert.Equal((SlashCommand.Memory, "copy work overwrite"), SlashCommands.Parse("/MEMORY  copy work overwrite "));
    }

    [Fact]
    public void Parse_MsgClearTakesNoArgument()
    {
        // /cmdcopy and /keycopy took the rest of the line here until 2026-10-09, when they became /profile push|pull's sections.
        Assert.Equal((SlashCommand.MsgClear, ""), SlashCommands.Parse("/clear history"));   // 2026-09-25: no argument (/cmdclear until 2026-10-10)
        Assert.Equal((SlashCommand.Overloaded, "all"), SlashCommands.Parse("/clear history all"));
    }

    [Fact]
    public void Parse_TheCommandsUnderAnotherWord_AreThemselves()
    {
        // 2026-12-14, the user's asks: /code-audit, /project-init, /imagine, /msgclear and /imgclear moved under /code, /comfy and /clear (the old
        // words unknown, Parse_RetiredWords_AreUnknown). The whole word only, case-blind; the rest is the command's argument.
        Assert.Equal((SlashCommand.CodeAudit, ""), SlashCommands.Parse("/code audit"));
        Assert.Equal((SlashCommand.CodeAudit, "diff security"), SlashCommands.Parse("/code Audit  diff security "));
        Assert.Equal((SlashCommand.Code, "auditing"), SlashCommands.Parse("/code auditing"));
        Assert.Equal((SlashCommand.Code, "./audit"), SlashCommands.Parse("/code ./audit"));
        Assert.Equal((SlashCommand.ProjectInit, ""), SlashCommands.Parse("/code init"));
        Assert.Equal((SlashCommand.VaultInit, ""), SlashCommands.Parse("/vault Init"));   // 2026-12-18
        Assert.Equal((SlashCommand.Vault, "./init"), SlashCommands.Parse("/vault ./init"));   // a folder so named
        Assert.Equal((SlashCommand.Vault, "Init ideas"), SlashCommands.Parse("/vault Init ideas"));   // the word alone since 2026-12-19: a folder's name may start with it
        Assert.Equal((SlashCommand.ProjectInit, "tests build"), SlashCommands.Parse("/code Init tests build"));
        Assert.Equal((SlashCommand.Code, "./init"), SlashCommands.Parse("/code ./init"));
        Assert.Equal((SlashCommand.Code, "initial"), SlashCommands.Parse("/code initial"));
        Assert.Equal((SlashCommand.Code, ""), SlashCommands.Parse("/code"));
        Assert.Equal((SlashCommand.Imagine, "a cat --seed 1"), SlashCommands.Parse("/comfy imagine a cat --seed 1"));
        Assert.Equal((SlashCommand.Imagine, ""), SlashCommands.Parse("/comfy Imagine"));
        Assert.Equal((SlashCommand.Comfy, "imagined"), SlashCommands.Parse("/comfy imagined"));
        Assert.Equal((SlashCommand.MsgClear, ""), SlashCommands.Parse("/CLEAR History"));
        Assert.Equal((SlashCommand.ImgClear, ""), SlashCommands.Parse("/clear Pictures"));
        Assert.Equal((SlashCommand.Overloaded, "x"), SlashCommands.Parse("/clear pictures x"));
        Assert.Equal((SlashCommand.Overloaded, "stuff"), SlashCommands.Parse("/clear stuff"));
        Assert.Equal((SlashCommand.Clear, ""), SlashCommands.Parse("/clear"));
        Assert.Equal((SlashCommand.Session, "here"), SlashCommands.Parse("/usage sessions here"));   // 2026-12-04, the table's first row
        Assert.Equal(SlashCommands.ClearPicturesWord, ImgClearText.Word);
        Assert.Equal(SlashCommand.CodeAudit, SlashCommands.Parse(NeonSidekick.Audits.AuditText.Word).Command);
        Assert.Equal(SlashCommand.ProjectInit, SlashCommands.Parse(NeonSidekick.ProjectInit.ProjectInitText.Word).Command);
        Assert.Equal(SlashCommand.Imagine, SlashCommands.Parse(SlashCommands.ComfyImagineWord).Command);
        Assert.Equal(SlashCommand.MsgClear, SlashCommands.Parse(SlashCommands.ClearHistoryWord).Command);
    }

    [Fact]
    public void Parse_PromptFileCopyIsTheRestOfTheLine()
    {
        // 2026-09-21: copy <profile> [force] rode on the argument the three took for reset; the parser still hands the words on, and since 2026-10-10 the handler answers them with its usage line (/profile push|pull persona copies now).
        Assert.Equal((SlashCommand.Profile, "persona copy work force"), SlashCommands.Parse("/profile persona copy work force"));
        Assert.Equal((SlashCommand.Profile, "operata  copy  work"), SlashCommands.Parse("/profile operata  copy  work "));   // trimmed, not collapsed: the handler splits
        Assert.Equal((SlashCommand.Profile, "vocalia copy work"), SlashCommands.Parse("/profile vocalia copy work"));
    }

    [Fact]
    public void Parse_ModelTakesAnArgument()
    {
        var (command, args) = SlashCommands.Parse("/model   qwen3-8b  ");
        Assert.Equal(SlashCommand.Model, command);
        Assert.Equal("qwen3-8b", args);
        Assert.Equal((SlashCommand.Model, "qwen3-8b"), SlashCommands.Parse("/model   qwen3-8b  "));
    }

    [Theory]
    [InlineData("/reasoning high", "high")]
    [InlineData("/REASONING  XHigh ", "XHigh")]
    [InlineData("/reasoning lots", "lots")]   // the menu decides whether it is a level
    [InlineData("/REASONING  low ", "low")]
    public void Parse_ReasoningTakesAnArgument(string line, string expectedArgs)
    {
        var (command, args) = SlashCommands.Parse(line);
        Assert.Equal(SlashCommand.Reasoning, command);
        Assert.Equal(expectedArgs, args);
    }

    [Theory]
    [InlineData("/compact", "")]
    [InlineData("/compact keep the file list", "keep the file list")]
    [InlineData("/Compact   what we decided about the icon  ", "what we decided about the icon")]
    public void Parse_CompactTakesAFocus(string line, string expectedArgs)
    {
        var (command, args) = SlashCommands.Parse(line);
        Assert.Equal(SlashCommand.Compact, command);
        Assert.Equal(expectedArgs, args);
    }

    [Theory]
    [InlineData("/server http://127.0.0.1:5000", "http://127.0.0.1:5000")]
    [InlineData("/Server   localhost:9  ", "localhost:9")]   // the screen decides whether it is a URL
    [InlineData("/SERVER  localhost:9 ", "localhost:9")]
    public void Parse_ServerTakesAnArgument(string line, string expectedArgs)
    {
        var (command, args) = SlashCommands.Parse(line);
        Assert.Equal(SlashCommand.Server, command);
        Assert.Equal(expectedArgs, args);
    }

    [Theory]
    [InlineData("/tts on", "on")]
    [InlineData("/TTS off", "off")]
    [InlineData("/tts maybe", "maybe")]   // the screen decides what the argument means
    public void Parse_TtsTakesAnArgument(string line, string expectedArgs)
    {
        var (command, args) = SlashCommands.Parse(line);
        Assert.Equal(SlashCommand.Tts, command);
        Assert.Equal(expectedArgs, args);
    }

    [Theory]
    [InlineData("/stt on", "on")]
    [InlineData("/STT off", "off")]
    [InlineData("/stt maybe", "maybe")]
    [InlineData("/stt wake on", "wake on")]             // /wake and /interrupt folded in, 2026-10-09
    [InlineData("/stt interrupt", "interrupt")]
    [InlineData("/stt destination draft", "destination draft")]   // 2026-12-19
    [InlineData("/stt pttkey F6", "pttkey F6")]
    public void Parse_VoiceTakesAnArgument(string line, string expectedArgs)
    {
        var (command, args) = SlashCommands.Parse(line);
        Assert.Equal(SlashCommand.Voice, command);
        Assert.Equal(expectedArgs, args);
    }

    [Theory]
    [InlineData("/memory remember my name is Chris", "my name is Chris")]
    [InlineData("/MEMORY   REMEMBER   I live in Leeds  ", "I live in Leeds")]
    [InlineData("/memory remember what does /forget do?", "what does /forget do?")]
    [InlineData("/memory Remember  my  cat", "my  cat")]   // the text as typed: its inner spacing kept
    [InlineData("/memory remember", "")]
    public void Parse_MemoryRememberTakesTheRestOfTheLine(string line, string expectedText)
    {
        // /remember <text> until 2026-11-20 (the user's call: one command for memories).
        var (command, args) = SlashCommands.Parse(line);
        Assert.Equal(SlashCommand.Memory, command);
        Assert.Equal(new MemoryAction(MemoryActionKind.Remember, Text: expectedText), ChatScreen.ParseMemoryArgs(args));
    }

    [Theory]
    [InlineData("/profile", "")]
    [InlineData("/profile work", "work")]
    [InlineData("/PROFILE  add  work ", "add  work")]
    [InlineData("/profile delete work", "delete work")]
    public void Parse_ProfileTakesTheRestOfTheLine(string line, string expectedArgs)
    {
        var (command, args) = SlashCommands.Parse(line);
        Assert.Equal(SlashCommand.Profile, command);
        Assert.Equal(expectedArgs, args);
    }

    [Theory]
    [InlineData("/timer", "")]
    [InlineData("/timer 10m cooking", "10m cooking")]
    [InlineData("/TIMER  stop  all ", "stop  all")]
    [InlineData("/timer 1h 30m the big pot", "1h 30m the big pot")]
    public void Parse_TimerTakesTheRestOfTheLine(string line, string expectedArgs)
    {
        var (command, args) = SlashCommands.Parse(line);
        Assert.Equal(SlashCommand.Timer, command);
        Assert.Equal(expectedArgs, args);
    }

    [Theory]
    [InlineData("/cwd", "")]
    [InlineData("/cwd default", "default")]
    [InlineData("/cwd ~", "~")]
    [InlineData("/CWD  D:/my files/notes ", "D:/my files/notes")]
    public void Parse_CwdTakesTheRestOfTheLine(string line, string expectedArgs)
    {
        var (command, args) = SlashCommands.Parse(line);
        Assert.Equal(SlashCommand.Cwd, command);
        Assert.Equal(expectedArgs, args);
    }

    [Theory]
    [InlineData("/tree", "")]
    [InlineData("/tree docs", "docs")]
    [InlineData("/TREE  sub folder/deeper ", "sub folder/deeper")]
    [InlineData("/tree  docs/deep ", "docs/deep")]
    public void Parse_TreeTakesTheRestOfTheLine(string line, string expectedArgs)
    {
        var (command, args) = SlashCommands.Parse(line);
        Assert.Equal(SlashCommand.Tree, command);
        Assert.Equal(expectedArgs, args);
    }

    [Theory]
    [InlineData("/read", "")]
    [InlineData("/read notes.md", "notes.md")]
    [InlineData("/READ  docs/a b.md ", "docs/a b.md")]
    public void Parse_ReadTakesTheRestOfTheLine(string line, string expectedArgs)
    {
        var (command, args) = SlashCommands.Parse(line);
        Assert.Equal(SlashCommand.Read, command);
        Assert.Equal(expectedArgs, args);
    }

    [Theory]
    [InlineData("/open README.md", SlashCommand.Open, "README.md")]
    [InlineData("/OPEN  sub folder/a b.txt ", SlashCommand.Open, "sub folder/a b.txt")]
    [InlineData("/delete", SlashCommand.Delete, "")]
    [InlineData("/Delete  old docs/a b.txt ", SlashCommand.Delete, "old docs/a b.txt")]
    public void Parse_OpenAndBrowseTakeTheRestOfTheLine(string line, SlashCommand expected, string expectedArgs)
    {
        Assert.Equal((expected, expectedArgs), SlashCommands.Parse(line));
    }

    [Theory]
    [InlineData("/explore", "")]
    [InlineData("/explore docs", "docs")]
    [InlineData("/Explore  sub folder ", "sub folder")]
    [InlineData("/EXPLORE  sub folder ", "sub folder")]
    public void Parse_ExploreTakesTheRestOfTheLine(string line, string expectedArgs)
    {
        var (command, args) = SlashCommands.Parse(line);
        Assert.Equal(SlashCommand.Explore, command);
        Assert.Equal(expectedArgs, args);
    }

    [Theory]
    [InlineData("/terminal", "")]
    [InlineData("/terminal docs", "docs")]
    [InlineData("/Terminal  sub folder ", "sub folder")]
    public void Parse_TerminalTakesTheRestOfTheLine(string line, string expectedArgs)
    {
        var (command, args) = SlashCommands.Parse(line);
        Assert.Equal(SlashCommand.Terminal, command);
        Assert.Equal(expectedArgs, args);
    }

    [Theory]
    [InlineData("/copy", "")]
    [InlineData("/copy 2", "2")]
    [InlineData("/copy all", "all")]
    [InlineData("/COPY  -1 ", "-1")]
    [InlineData("/COPY  2 ", "2")]
    public void Parse_CopyTakesTheRestOfTheLine(string line, string expectedArgs)
    {
        var (command, args) = SlashCommands.Parse(line);
        Assert.Equal(SlashCommand.Copy, command);
        Assert.Equal(expectedArgs, args);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/bogus")]
    [InlineData("/////")]
    public void Parse_AnUnknownWord_IsUnknown(string line)
    {
        Assert.Equal(SlashCommand.Unknown, SlashCommands.Parse(line).Command);
    }

    // A command we know, given an argument it does not take: its own case since 2026-09-17, the
    // argument kept, so the screen says the command takes nothing instead of calling it unknown.
    [Theory]
    [InlineData("/exit the program please", "the program please")]
    [InlineData("/clear everything", "everything")]
    [InlineData("/new everything", "everything")]
    [InlineData("/about x", "x")]
    [InlineData("/draft notes.txt", "notes.txt")]   // 2026-09-19: the editor is the argument, never a file
    public void Parse_AKnownCommandWithAnArgumentItDoesNotTake_IsOverloaded(string line, string args)
    {
        Assert.Equal((SlashCommand.Overloaded, args), SlashCommands.Parse(line));
    }

    // /usage context (2026-11-01, the Context tab): no longer Overloaded; the handler judges the word, any other its usage error.
    [Theory]
    [InlineData("/usage context", "context")]
    [InlineData("/usage reset", "reset")]
    public void Parse_UsageWithAWord_IsUsage(string line, string args)
    {
        Assert.Equal((SlashCommand.Usage, args), SlashCommands.Parse(line));
    }

    // /help <words> (2026-10-14, the user's ask): no longer Overloaded; the words are what the model looks up.
    [Theory]
    [InlineData("/help claude", "claude")]
    [InlineData("/help  how do I change the voice ", "how do I change the voice")]
    [InlineData("/HELP me", "me")]
    public void Parse_HelpWithWords_IsHelp(string line, string args)
    {
        Assert.Equal((SlashCommand.Help, args), SlashCommands.Parse(line));
    }

    [Fact]
    public void TakesArgument_IsTheOneList()
    {
        SlashCommand[] withArgument =
        [
            SlashCommand.Compact, SlashCommand.Server, SlashCommand.Model, SlashCommand.Reasoning, SlashCommand.Sampling, SlashCommand.Theme, SlashCommand.Mark, SlashCommand.Avatar,   // /mark <color> 2026-10-18; /avatar [emoji|words|clear] 2026-10-10; /theme [name] 2026-09-23; /sampling [field value] 2026-09-28
            SlashCommand.Tts, SlashCommand.Voice, SlashCommand.Read, SlashCommand.View, SlashCommand.Imagine, SlashCommand.Comfy, SlashCommand.Echo,   // /comfy imagine 2026-09-24
            SlashCommand.Learn,
            SlashCommand.Help,   // /help <words> 2026-10-14: the model looks them up with neon_help
            SlashCommand.Memory, SlashCommand.Profile, SlashCommand.Prompts, SlashCommand.Timer,   // /srvcopy, /cmdcopy and /keycopy here until 2026-10-09 (folded into /profile push|pull); /memory 2026-09-22 (forget, then copy <profile> [overwrite], the folded /memcopy)
            SlashCommand.Cwd, SlashCommand.Tree, SlashCommand.Vault, SlashCommand.Explore, SlashCommand.Open, SlashCommand.Delete, SlashCommand.Browser, SlashCommand.Terminal, SlashCommand.Code, SlashCommand.Shortcut, SlashCommand.Copy, SlashCommand.Session, SlashCommand.Rename, SlashCommand.GitUser,   // /browser [url] 2026-10-13; /shortcut [profile] [--log] 2026-10-07; /vault [path] 2026-09-23; /terminal [folder] 2026-10-03; /rename [name] 2026-10-05
            SlashCommand.Loop, SlashCommand.Plan, SlashCommand.CodeAudit, SlashCommand.BotChat, SlashCommand.Claude, SlashCommand.Advisor, SlashCommand.Cmd, SlashCommand.Queue, SlashCommand.Skills, SlashCommand.Bench, SlashCommand.HomeAssistant, SlashCommand.Docker, SlashCommand.EventLog, SlashCommand.Net, SlashCommand.Services, SlashCommand.Tasks, SlashCommand.Ad, SlashCommand.Monitor, SlashCommand.Midi, SlashCommand.Camera, SlashCommand.Screen, SlashCommand.YouTube, SlashCommand.Video, SlashCommand.Shopping, SlashCommand.Print, SlashCommand.Pdf, SlashCommand.Docx, SlashCommand.Perf, SlashCommand.HomeBar, SlashCommand.Toolbar, SlashCommand.Header, SlashCommand.Ask, SlashCommand.Rewind, SlashCommand.Undo, SlashCommand.Log, SlashCommand.Process, SlashCommand.Update, SlashCommand.Tools, SlashCommand.Settings, SlashCommand.Find, SlashCommand.WebUi,
            SlashCommand.Splash, SlashCommand.Pasted,   // 2026-10-18: view|thumbs|purge (/splash took nothing until then)
            SlashCommand.Render,   // 2026-11-27: view|thumbs|purge
            SlashCommand.Commands, SlashCommand.Custom,   // 2026-10-30: /commands new|save <name>, and a custom command's text
            SlashCommand.Usage,   // 2026-11-01: /usage context, the pane on its Context tab
            SlashCommand.ProjectInit,   // 2026-11-23: /code init [<focus> ...]
            SlashCommand.Private,   // 2026-11-25: /private [on|off] (new until 2026-11-30)
            SlashCommand.Favorites,   // 2026-11-29: /favorites list|attach|… (the picture favorites plan)
            SlashCommand.Shell,   // 2026-12-01: /shell doctor|check|env|isolation|policy|police
            SlashCommand.HuggingFace,   // 2026-12-05: /hf [<search>]
            SlashCommand.Downloads,   // 2026-12-07: /downloads [clear]
            SlashCommand.Window,   // 2026-12-20: /window [size|reset]
            SlashCommand.Export,   // 2026-12-23: /export [md|html|pdf|docx]
            SlashCommand.Tangent,   // 2026-12-20: /tangent [<name>]
            // /webui [on|off|copy|reset] 2026-10-14; /advisor 2026-10-10; /cmd <command> 2026-10-09; /find [words] 2026-10-07; /process [id] 2026-10-05; /settings <words> | changed 2026-10-04; /pdf later on 2026-10-03; /tools <group> 2026-10-03; /log [--file] later on 2026-10-02; /camera and /docker 2026-10-02; /header [on|off] later still on 2026-10-01; /toolbar [on|off] later on 2026-09-30; /rewind [n] 2026-09-30; /perfbar later on 2026-09-29; /print 2026-09-28; /ha 2026-09-28; /bench 2026-09-28; /claude 2026-09-27; /skills add 2026-09-26; /plan 2026-09-26; /botchat 2026-09-24; 2026-09-21 (/queue clear later that day; /skills with edit <name> from then until 2026-09-23); /tools off the list later on 2026-09-22, its expand and collapse root words
        ];
        foreach (var command in Enum.GetValues<SlashCommand>())
        {
            Assert.Equal(withArgument.Contains(command), SlashCommands.TakesArgument(command));
        }
    }

    [Theory]
    [InlineData("/profile persona reset", SlashCommand.Profile, "persona reset")]
    [InlineData("/PROFILE  Persona  Reset ", SlashCommand.Profile, "Persona  Reset")]
    [InlineData("/profile persona pirate", SlashCommand.Profile, "persona pirate")]     // the handler judges the word (the usage line)
    [InlineData("/profile operata reset", SlashCommand.Profile, "operata reset")]
    [InlineData("/profile vocalia loud", SlashCommand.Profile, "vocalia loud")]
    [InlineData("/sys persona reset", SlashCommand.Unknown, "persona reset")]   // /sys folded into /usage on 2026-12-12, no alias
    public void Parse_PromptFilesTakeTheRestOfTheLine(string line, SlashCommand expected, string expectedArgs)
    {
        // Since 2026-09-16: `reset` removes the file; before, any argument made the line unknown. Under /sys from 2026-10-09, /usage from 2026-12-12, /profile since 2026-12-19.
        var (command, args) = SlashCommands.Parse(line);
        Assert.Equal(expected, command);
        Assert.Equal(expectedArgs, args);
        Assert.True(expected != SlashCommand.Profile || NeonSidekick.App.ChatScreen.IsPromptFileWord(args));   // /profile routes the file words; /sys is unknown, whatever follows
    }

    [Fact]
    public void Completions_AreTheBaseCommandsSorted_WithTheirSummaries_NoAlias()
    {
        var items = SlashCommands.Completions;

        Assert.Equal(SlashCommands.HelpEntries.Count, items.Count);
        Assert.Equal(items.Select(i => i.Text).OrderBy(t => t, StringComparer.Ordinal), items.Select(i => i.Text));
        Assert.Equal("/about", items[0].Text);
        Assert.Equal("/youtube", items[^1].Text);   // /window until 2026-10-05
        Assert.DoesNotContain(items, i => i.Text is "//" or "///" or "////");   // the alias is never a row (nor the two that came and went on 2026-09-21)
        Assert.Contains(items, i => i.Text == "/loop");   // 2026-09-21
        Assert.All(SlashCommands.HelpEntries, e => Assert.Contains(new NeonSidekick.UI.CompletionItem(e.Command, e.Summary), items));
        Assert.Equal(["/sampling", "/screen", "/server", "/services", "/sessions", "/settings", "/shell", "/shopping", "/shortcut", "/skills", "/splash", "/stt"], items.Where(i => i.Text.StartsWith("/s", StringComparison.Ordinal)).Select(i => i.Text));
        Assert.Equal(["/tangent", "/tasks", "/terminal", "/theme", "/timer", "/toolbar", "/tools", "/tree", "/tts"], items.Where(i => i.Text.StartsWith("/t", StringComparison.Ordinal)).Select(i => i.Text));   // /tools among them since 2026-09-19
    }

    /// <summary>
    /// <c>/shell</c> (2026-12-01, the user's picks; <c>/tools shell allowed|police</c> from 2026-10-09 until then): bare the Shell tab, the
    /// three settings bare to land on their rows or with a value to set, the reports, and each wrong word its own usage line. Words ignore case.
    /// </summary>
    [Fact]
    public void Shell_TakesItsForms_ByWord()
    {
        Assert.Equal((SlashCommand.Shell, "police"), SlashCommands.Parse("/shell police"));
        Assert.Equal(new ShellCommandArgs(ShellVerb.Tab), ShellCommand.Parse("  "));
        Assert.Equal(new ShellCommandArgs(ShellVerb.PoliceLand), ShellCommand.Parse("  POLICE "));
        Assert.Equal(new ShellCommandArgs(ShellVerb.PoliceSet, "off"), ShellCommand.Parse("police Off"));
        Assert.Equal(new ShellCommandArgs(ShellVerb.PolicyLand), ShellCommand.Parse("policy"));
        Assert.Equal(new ShellCommandArgs(ShellVerb.PolicySet, "yolo"), ShellCommand.Parse("policy YOLO"));
        Assert.Equal(new ShellCommandArgs(ShellVerb.IsolationLand), ShellCommand.Parse("isolation"));
        Assert.Equal(new ShellCommandArgs(ShellVerb.Purge), ShellCommand.Parse("isolation purge"));
        Assert.Equal(new ShellCommandArgs(ShellVerb.Check, "git status"), ShellCommand.Parse("check git status"));
        Assert.Equal(new ShellCommandArgs(ShellVerb.Doctor), ShellCommand.Parse("doctor"));
        Assert.Equal(new ShellCommandArgs(ShellVerb.Usage, ShellText.Usage), ShellCommand.Parse("allowed"));   // /tools shell allowed's word is no form
        Assert.Equal(new ShellCommandArgs(ShellVerb.Usage, ShellText.Usage), ShellCommand.Parse("doctor now"));
        Assert.Equal(new ShellCommandArgs(ShellVerb.Usage, ShellText.PoliceUsage), ShellCommand.Parse("police strings"));
        Assert.Equal(new ShellCommandArgs(ShellVerb.Usage, ShellText.PolicyUsage), ShellCommand.Parse("policy maybe"));
        Assert.Equal(new ShellCommandArgs(ShellVerb.Usage, ShellText.IsolationUsage), ShellCommand.Parse("isolation now"));
        Assert.Equal(new ShellCommandArgs(ShellVerb.Usage, ShellText.CheckUsage), ShellCommand.Parse("check"));
        Assert.Equal(SettingsField.ShellPolice, ShellCommand.Parse("police on").Field);
        Assert.True(ShellCommand.Parse("police off").Asks);
        Assert.False(ShellCommand.Parse("police on").Asks);
        Assert.True(ShellCommand.Parse("env").Reads);
        Assert.Equal("/shell police", ShellText.PoliceLandingLine);
    }

    [Fact]
    public void Vault_IsABareCommand()
    {
        // /vault (2026-09-22): the vault's tree; a folder under it since 2026-09-23, as /tree takes one.
        Assert.Equal((SlashCommand.Vault, ""), SlashCommands.Parse("/vault"));
        Assert.Equal((SlashCommand.Vault, ""), SlashCommands.Parse("  /VAULT "));
        Assert.Equal((SlashCommand.Vault, "Notes"), SlashCommands.Parse("/vault Notes"));
        Assert.True(SlashCommands.TakesArgument(SlashCommand.Vault));
        Assert.Contains(SlashCommands.Completions, i => i.Text == "/vault");
    }

    [Fact]
    public void Log_IsACommand_InAnyRun_AndTakesTheFileSwitch()
    {
        // /log (2026-09-22, the user's ask): only with --log until 2026-10-02, when the bare word took to the log window and
        // the file moved to /log file; a command in every run since, its argument the handler's to judge.
        Assert.Equal((SlashCommand.Log, ""), SlashCommands.Parse("/log"));
        Assert.Equal((SlashCommand.Log, ""), SlashCommands.Parse("  /LOG  "));
        Assert.Equal((SlashCommand.Log, "file"), SlashCommands.Parse("/log file"));
        Assert.Equal((SlashCommand.Log, "path"), SlashCommands.Parse("/log path"));
        Assert.Equal((SlashCommand.Log, "now"), SlashCommands.Parse("/log now"));
        Assert.True(SlashCommands.TakesArgument(SlashCommand.Log));
    }

    [Fact]
    public void Process_IsACommand_WithAnOptionalId_OnTheAdvancedTab()
    {
        // /process (2026-10-05, the user's pick): the list bare, the process window with an id; the handler judges the id.
        Assert.Equal((SlashCommand.Process, ""), SlashCommands.Parse("/process"));
        Assert.Equal((SlashCommand.Process, "proc_3f"), SlashCommands.Parse("  /PROCESS proc_3f "));
        Assert.True(SlashCommands.TakesArgument(SlashCommand.Process));
        Assert.Contains("/process", SlashCommands.Words);
        var entries = SlashCommands.HelpEntries.ToList();
        int process = entries.FindIndex(e => e.Command == "/process");
        Assert.Equal("/private", entries[process - 1].Command);   // /private 2026-11-25
        Assert.Equal("/profile", entries[process + 1].Command);
        Assert.False(SlashCommands.IsBasic(entries[process]));
        Assert.Contains(SlashCommands.Completions, i => i.Text == "/process");
    }

    [Fact]
    public void Help_HasTheLogRow_InItsSortedPlace()
    {
        var entries = SlashCommands.HelpEntries.ToList();
        int log = entries.FindIndex(e => e.Command == "/log");
        Assert.True(log > 0);
        Assert.Equal("/learn", entries[log - 1].Command);   // A to Z since 2026-09-27 (directly above /help until then)
        Assert.Equal("/loop", entries[log + 1].Command);
        Assert.Contains("/log", SlashCommands.Words);
        Assert.Contains(Row(entries[log - 1]) + Row(entries[log]) + Row(entries[log + 1]), SlashCommands.HelpText);
        Assert.Contains(Row("/log", entries[log].Summary, "/log", "/log file", "/log path"), SlashCommands.HelpText);   // all three forms, stacked
        Assert.Contains(new NeonSidekick.UI.CompletionItem("/log", entries[log].Summary), SlashCommands.Completions);
        Assert.Contains(SlashCommands.CompletionsWithoutExit, i => i.Text == "/log");
        Assert.False(SlashCommands.IsBasic(entries[log]));
    }

    [Fact]
    public void CompletionsWithoutExit_IsCompletionsLessExit_InTheSameOrder()
    {
        // The list under Hide /exit autocomplete (2026-09-18): /exit is a word to type in full, never a row to pick by mistake.
        var items = SlashCommands.CompletionsWithoutExit;

        Assert.Equal(SlashCommands.Completions.Count - 1, items.Count);
        Assert.Equal(SlashCommands.Completions.Where(i => i.Text != "/exit"), items);
        Assert.DoesNotContain(items, i => i.Text == "/exit");
        Assert.Contains(SlashCommands.Completions, i => i.Text == "/exit");
        Assert.Equal(SlashCommand.Exit, SlashCommands.Parse("/exit").Command);   // typed in full it still exits
    }

    /// <summary>
    /// Every word that was a command once and went, with and without an argument: unknown, never
    /// silently some other command. One fact over the list rather than a theory row each
    /// (2026-09-24): the per-word history lives in git, the list here only has to grow.
    /// </summary>
    [Fact]
    public void Parse_RetiredWords_AreUnknown()
    {
        string[] retired =
        [
            // The tool switches, later on 2026-09-18: the settings rows are the one switch (/ask back on 2026-11-29, the user's ask).
            "/files", "/files off", "/web", "/web on",
            // Every alias but //, 2026-09-16; /// and //// came and went on 2026-09-21.
            "/?", "/cls", "/cls everything", "/comp keep it", "/srv", "/mod", "/reason high", "/int on", "/rem x", "/mem", "/mem 2",
            "/use", "/use reset", "/prof", "/tim 5m", "/cd ~", "/dir", "/ls docs", "/ex", "/cp all", "/win", "/win 80x24", "/ab", "/ab x",
            "/quit", "///", "////", "/config", "/config x",
            // Renamed or folded into another command's words.
            "/sysprompt tools", "/windowsize", "/session", "/forget", "/forget everything", "/memcopy", "/memcopy work",
            "/skill", "/skill now", "/git", "/git user", "/git user force",   // /gituser since 2026-09-26
            "/perf", "/perf gauge",   // /perfbar since 2026-10-04
            "/thumbs", "/thumbs docs",   // /view <path> --thumbs since later on 2026-10-04
            "/cmdcopy", "/cmdcopy work", "/keycopy work", "/srvcopy", "/srvcopy work",   // /profile push|pull's sections since 2026-10-09
            "/cmdlist", "/cmdlist all", "/police", "/police off",   // /tools shell allowed|police since 2026-10-09
            "/persona", "/persona reset", "/operata", "/operata copy work", "/vocalia", "/vocalia reset",   // /profile persona|operata|vocalia since 2026-12-19
            "/wake", "/wake on", "/interrupt", "/interrupt off",   // /stt wake|interrupt since 2026-10-09
            "/speak", "/speak notes.md", "/speak 3",   // /read since later on 2026-10-09
            "/cmdclear", "/cmdclear all",   // /msgclear since 2026-10-10
            // Under another command's word since 2026-12-14 (the user's asks): /code audit, /code init, /comfy imagine, /clear history, /clear pictures.
            "/code-audit", "/code-audit open", "/code-audit diff security", "/project-init", "/project-init build and test",
            "/imagine", "/imagine a cat --seed 1", "/msgclear", "/msgclear all", "/imgclear",
        ];

        Assert.All(retired, line => Assert.Equal(SlashCommand.Unknown, SlashCommands.Parse(line).Command));
    }

    [Theory]
    [InlineData("what does /clear do?")]
    [InlineData("quit")]
    [InlineData("")]
    [InlineData("  hello  ")]
    public void Parse_NotStartingWithSlash_IsAMessage(string line)
    {
        Assert.Equal(SlashCommand.None, SlashCommands.Parse(line).Command);
    }

    /// <summary>
    /// An entry's lines of <see cref="SlashCommands.HelpText"/> built the way the text builds them — through the measured widths,
    /// never a literal run of spaces: the label, the description, the first form, and each further form under it (2026-10-05).
    /// </summary>
    private static string Row(string label, string summary, params string[] forms)
    {
        string head = "  " + label.PadRight(SlashCommands.LabelWidth + SlashCommands.HelpColumnGap);
        if (forms.Length == 0)
        {
            return head + summary + "\n";
        }

        string under = new(' ', head.Length + SlashCommands.DescriptionWidth + SlashCommands.HelpColumnGap);
        return head + summary.PadRight(SlashCommands.DescriptionWidth + SlashCommands.HelpColumnGap) + forms[0] + "\n" + string.Concat(forms.Skip(1).Select(f => under + f + "\n"));
    }

    private static string Row(SlashCommands.HelpEntry entry) => Row(entry.Label, entry.Summary, [.. Help.HelpSyntax.Forms(entry.Command)]);

    [Fact]
    public void HelpText_NamesEveryCommandAndTheKeys()
    {
        foreach (var word in SlashCommands.Words)
        {
            Assert.Contains(word, SlashCommands.HelpText);
        }

        Assert.Contains("Esc", SlashCommands.HelpText);
        Assert.DoesNotContain("Ctrl+Q", SlashCommands.HelpText);
        Assert.DoesNotContain("(also", SlashCommands.HelpText);
        string Summary(string command) => SlashCommands.HelpEntries.Single(e => e.Command == command).Summary;
        Assert.StartsWith("Commands:\n" + Row("/about", Summary("/about")) + Row(SlashCommands.HelpEntries.Single(e => e.Command == "/ad")) + Row(SlashCommands.HelpEntries.Single(e => e.Command == "/advisor")) + Row(SlashCommands.HelpEntries.Single(e => e.Command == "/ask")) + Row(SlashCommands.HelpEntries.Single(e => e.Command == "/avatar")) + Row(SlashCommands.HelpEntries.Single(e => e.Command == "/bench")) + Row(SlashCommands.HelpEntries.Single(e => e.Command == "/botchat")), SlashCommands.HelpText);   // /bench since 2026-11-26   // A to Z since 2026-09-27 (the user's call); /settings led the grouped list until then
        Assert.Contains(Row("/settings, //", Summary("/settings"), "/settings", "/settings <words>", "/settings changed"), SlashCommands.HelpText);
        Assert.Contains(
            Row("/profile", Summary("/profile"), "/profile [<name>]", "/profile add|delete <name>", "/profile add <name> --default", "/profile add <name> --root", "/profile rename <name> <new-name>", "/profile reset [<name>] [--all]", "/profile push|pull <name>",
                "/profile push|pull keys <name>", "/profile push|pull servers <name>", "/profile push|pull homeassistant <name>", "/profile push|pull toolbar <name>",
                "/profile push|pull perfbar <name>", "/profile push|pull statusbar <name>", "/profile push|pull barorder <name>", "/profile push|pull allowed <name> [overwrite]",
                "/profile push|pull history <name> [overwrite]", "/profile push|pull memory <name> [overwrite]", "/profile push|pull prompts <name> [overwrite]", "/profile push|pull mcp <name> [overwrite]", "/profile push|pull links <name> [overwrite]",
                "/profile push|pull youtube <name> [overwrite]", "/profile push|pull midi <name> [overwrite]", "/profile push|pull monitors <name> [overwrite]", "/profile push|pull commands <name> [overwrite]", "/profile push|pull skills <name>", "/profile push|pull policestrings <name> [overwrite]",
                "/profile push|pull persona <name> [overwrite]", "/profile push|pull operata <name> [overwrite]", "/profile push|pull vocalia <name> [overwrite]", "/profile push|pull avatar user|model <name>", "/profile edit|reload",
                "/profile persona [reset]", "/profile persona template [<id>]", "/profile operata [reset]", "/profile vocalia [reset]"),
            SlashCommands.HelpText);   // edit and reload 2026-09-21, push and pull 2026-09-28, their sections 2026-10-09, the prompt files 2026-10-10, the avatars 2026-10-12, memory and prompts 2026-10-13, mcp, links, youtube (videos until 2026-11-08), monitors and skills 2026-10-25, the home and the bars 2026-10-26; one form a line since 2026-10-05
        Assert.Contains(Row("/new", Summary("/new")), SlashCommands.HelpText);   // a bare command: no forms column (/clear until 2026-12-14, when it took history and pictures)
        Assert.Contains(Row("/clear", Summary("/clear"), "/clear", "/clear history", "/clear pictures"), SlashCommands.HelpText);
        Assert.Contains(Row("/timer", Summary("/timer"), "/timer [<duration> [<name>]]", "/timer <duration> [<name>] -- <prompt>", "/timer stopwatch [<name>]", "/timer stop <name>|all"), SlashCommands.HelpText);
        Assert.All(SlashCommands.HelpEntries, e => Assert.Contains(Row(e), SlashCommands.HelpText));
        Assert.DoesNotContain("M5", SlashCommands.HelpText);
        Assert.EndsWith("push-to-talk key (F4 unless changed) = talk", SlashCommands.HelpText);

        // No blank lines anywhere: one list since 2026-09-27 (a blank line ahead of every group but the first until then).
        Assert.DoesNotContain("\n\n", SlashCommands.HelpText);
    }

    [Fact]
    public void HelpEntry_Label_IsTheCommandAndItsAliases()
    {
        Assert.Equal("/tree, /dir, /ls", new SlashCommands.HelpEntry("/tree", "x", "/dir", "/ls").Label);   // the record still joins them; the table lists none but //
        Assert.Equal("/settings, //", new SlashCommands.HelpEntry("/settings", "x", "//").Label);
        Assert.Equal("/tools", SlashCommands.HelpEntries.Single(e => e.Command == "/tools").Label);     // "/tools, ///" for part of 2026-09-21
        Assert.Equal("/skills", SlashCommands.HelpEntries.Single(e => e.Command == "/skills").Label);   // "/skills, ////" the same day
        Assert.Equal("/usage", new SlashCommands.HelpEntry("/usage", "x").Label);
    }

    [Fact]
    public void BasicCommands_AreRealCommands_AndTheTabTitlesArePinned()
    {
        // The basic tab's list (later on 2026-09-27, the user's): a rename or a typo would drop a row silently.
        Assert.Equal(42, SlashCommands.BasicCommands.Count);   // /export 2026-12-23   // /catalog 2026-12-23   // /hf 2026-12-20 (the user's pick)   // /msgclear left 2026-12-14 (/clear history)   // /code 2026-12-13   // /sys gone 2026-12-12 (into /usage)   // /shell 2026-12-01   // /ask 2026-11-29   // /private 2026-11-25   // /remember left 2026-11-20 (folded into /memory)   // /usage 2026-11-07 (the user's pick)   // /commands 2026-10-30 (the custom commands plan)   // /undo 2026-10-28 (the checkpoints plan)   // /mark and /theme 2026-10-25   // /prompts 2026-10-13   // /avatar 2026-10-11   // /msgclear 2026-10-10   // /wake gone 2026-10-09 (into /stt)   // /rename 2026-10-05   // /terminal later on 2026-10-03; /about, /explore, /perfbar, /stt, /toolbar, /tts and /wake 2026-10-03; /rewind 2026-09-30, the user's picks
        Assert.All(SlashCommands.BasicCommands, c => Assert.Contains(SlashCommands.HelpEntries, e => e.Command == c));
        Assert.Equal("Basic", SlashCommands.BasicTabTitle);
        Assert.Equal("Advanced", SlashCommands.AdvancedTabTitle);
    }

    /// <summary><c>/catalog</c> (2026-12-23) takes nothing: words after it are the usual answer, not a filter.</summary>
    [Fact]
    public void Catalog_Parses_AndTakesNothing()
    {
        Assert.Equal((SlashCommand.Catalog, ""), SlashCommands.Parse("/catalog"));
        Assert.Equal(SlashCommand.Catalog, SlashCommands.Parse("/CATALOG ").Command);
        Assert.Equal(SlashCommand.Overloaded, SlashCommands.Parse("/catalog qwen").Command);
        Assert.False(SlashCommands.TakesArgument(SlashCommand.Catalog));
    }

    [Fact]
    public void HelpEntries_AreTheCommandLines_AToZ()
    {
        // One list, A to Z by the command (ordinal), no groups (2026-09-27, the user's call: the Commands tab had grown
        // cramped; nine hand-ordered groups until then — their history is in git).
        Assert.Equal(97, SlashCommands.HelpEntries.Count);   // /export 2026-12-23   // /catalog 2026-12-23   // /tangent 2026-12-20   // /code-audit, /project-init, /imagine, /msgclear and /imgclear gone 2026-12-14 (under /code, /comfy and /clear)   // /code and /imgclear 2026-12-13   // /sys gone 2026-12-12 (into /usage)   // /downloads 2026-12-07 (the downloads pane)   // /hf 2026-12-05 (the Hugging Face plan)   // /shell 2026-12-01 (the shell sandboxing plan)   // /ask 2026-11-29 (the line-undo plan, §6)   // /favorites 2026-11-29 (the picture favorites plan)   // /render 2026-11-27 (the render folder)   // /private 2026-11-25 (the private-conversations plan)   // /project-init 2026-11-23 (the project-init plan)   // /remember left 2026-11-20 (folded into /memory)   // /video 2026-11-12 (the video-files plan)   // /midi 2026-11-12 (the MIDI plan)   // /commands 2026-10-30 (the custom commands plan)   // /docx 2026-10-29 (the Office writing plan)   // /undo 2026-10-28 (the checkpoints plan)   // /monitors 2026-10-23 (the monitors plan)   // /pasted later still on 2026-10-18   // /mark later still on 2026-10-18   // /code-audit 2026-10-18   // /ad, /net, /services and /tasks later still on 2026-10-15 (the admin-tools plan)   // /eventlog 2026-10-15   // /webui 2026-10-14   // /prompts 2026-10-13   // /browser 2026-10-13   // /homebar 2026-10-12   // /shopping 2026-10-11   // /avatar later on 2026-10-10   // /advisor 2026-10-10   // /wake and /interrupt gone 2026-10-09 (into /stt)   // /open and /browse 2026-10-09   // /persona, /operata and /vocalia gone 2026-10-09 (into /sys)     // /cmdlist and /police gone 2026-10-09 (into /tools shell)   // /cmd 2026-10-09   // /cmdcopy, /keycopy and /srvcopy gone 2026-10-09 (into /profile push|pull)   // /shortcut later still on 2026-10-07   // /find later on 2026-10-07   // /srvcopy 2026-10-07   // /youtube later still on 2026-10-05   // /rename later on 2026-10-05   // /process 2026-10-05   // /thumbs later still on 2026-10-04, folded into /view --thumbs after it   // /keycheck later on 2026-10-04   // /screen 2026-10-04   // /terminal later on 2026-10-03   // /pdf 2026-10-03   // /log in every run later on 2026-10-02   // /camera and /docker 2026-10-02   // /header later still on 2026-10-01   // /emptytrash went 2026-10-01   // /toolbar later on 2026-09-30   // /rewind 2026-09-30   // /keycopy, then /sampling, then /bench, then /ha, then /print, since 2026-09-28; /perfbar later on 2026-09-29
        Assert.Equal(
        [
            "/about", "/ad", "/advisor", "/ask", "/avatar", "/bench", "/botchat", "/browser", "/camera", "/catalog", "/claude", "/clear", "/cmd", "/code", "/collapse", "/comfy", "/commands", "/compact", "/copy", "/cwd",
            "/delete", "/docker", "/docx", "/downloads", "/draft", "/echo", "/eventlog", "/exit", "/expand", "/explore", "/export", "/favorites", "/find", "/gituser", "/ha", "/header", "/help", "/hf", "/homebar", "/keycheck", "/learn", "/log",
            "/loop", "/mark", "/mcp", "/memory", "/midi", "/model", "/monitors", "/net", "/new", "/open", "/pasted", "/pdf", "/perfbar", "/plan", "/print", "/private", "/process", "/profile", "/prompts", "/queue", "/read", "/reasoning",
            "/rename", "/render", "/rewind", "/sampling", "/screen", "/server", "/services", "/sessions", "/settings", "/shell", "/shopping", "/shortcut", "/skills", "/splash", "/stt", "/tangent", "/tasks", "/terminal", "/theme", "/timer", "/toolbar", "/tools",
            "/tree", "/tts", "/undo", "/update", "/usage", "/vault", "/video", "/view", "/webui", "/window", "/youtube",
        ], SlashCommands.HelpEntries.Select(e => e.Command));
        Assert.Equal(SlashCommands.HelpEntries.Select(e => e.Command).OrderBy(c => c, StringComparer.Ordinal), SlashCommands.HelpEntries.Select(e => e.Command));

        // Each description says what the command covers in a few words (2026-10-05, the user's ask: the summaries had grown
        // too tight with every form folded in): lowercase first, no full stop, no command word or form in it, 40 cells at most.
        // The forms are HelpCommands' (HelpSyntaxTests holds them to the notation).
        Assert.All(SlashCommands.HelpEntries, e =>
        {
            Assert.False(string.IsNullOrWhiteSpace(e.Summary), e.Command);
            Assert.True(char.IsLower(e.Summary[0]), e.Command + ": " + e.Summary);
            Assert.False(e.Summary.EndsWith('.'), e.Command + ": " + e.Summary);
            Assert.DoesNotContain("/", e.Summary);
            Assert.True(e.Summary.Length <= 40, e.Command + ": " + e.Summary);
        });
        Assert.Equal(SlashCommands.HelpEntries.Max(e => e.Summary.Length), SlashCommands.DescriptionWidth);

        // Every word is one entry's command or one of its aliases — never in a summary.
        var labels = SlashCommands.HelpEntries.SelectMany(e => e.Aliases.Prepend(e.Command)).ToList();
        Assert.Equal(labels, labels.Distinct());
        Assert.Equal(SlashCommands.Words.OrderBy(w => w), labels.OrderBy(w => w));
        Assert.All(SlashCommands.HelpEntries, e => Assert.DoesNotContain("(also", e.Summary));
        Assert.All(SlashCommands.HelpEntries, e => Assert.Equal(SlashCommands.Parse(e.Command).Command, SlashCommands.Parse(e.Label.Split(", ")[^1]).Command));

        // The column is measured, not written down: the widest label today.
        Assert.Equal(SlashCommands.HelpEntries.Max(e => e.Label.Length), SlashCommands.LabelWidth);
        Assert.Equal("/settings, //".Length, SlashCommands.LabelWidth);   // 13 since every other alias went (2026-09-16); 22 while it was /settings, /config, //; "/skills, ////" (part of 2026-09-21) was 13 too

        // The plain text is the heading, each entry's lines in the same order (its forms stacked under the first), and the key
        // line — no blank lines.
        Assert.Equal("Commands:\n" + string.Concat(SlashCommands.HelpEntries.Select(Row)) + SlashCommands.KeysLine, SlashCommands.HelpText);
    }

    /// <summary>The words the hint row and the toolbar send through the line hooks (2026-09-18, 2026-09-21): each parses to its command, so the pane opens as the typed command's does.</summary>
    [Fact]
    public void HookWords_ArePinned_AndParseToTheirCommands()
    {
        Assert.Equal("/queue", SlashCommands.QueueWord);
        Assert.Equal("/usage", SlashCommands.UsageWord);
        Assert.Equal("/settings", SlashCommands.SettingsWord);
        Assert.Equal("/skills", SlashCommands.SkillsWord);
        Assert.Equal("/tools", SlashCommands.ToolsWord);
        Assert.Equal("/mcp", SlashCommands.McpWord);
        Assert.Equal((SlashCommand.Queue, ""), SlashCommands.Parse(SlashCommands.QueueWord));
        Assert.Equal((SlashCommand.Usage, ""), SlashCommands.Parse(SlashCommands.UsageWord));
        Assert.Equal((SlashCommand.Settings, ""), SlashCommands.Parse(SlashCommands.SettingsWord));
        Assert.Equal((SlashCommand.Skills, ""), SlashCommands.Parse(SlashCommands.SkillsWord));
        Assert.Equal((SlashCommand.Tools, ""), SlashCommands.Parse(SlashCommands.ToolsWord));
        Assert.Equal((SlashCommand.Mcp, ""), SlashCommands.Parse(SlashCommands.McpWord));
        Assert.Equal((SlashCommand.Unknown, ""), SlashCommands.Parse("/sys"));   // folded into /usage on 2026-12-12, no alias
    }

    /// <summary><c>/rewind</c> (2026-09-30): a command with an optional count, on the basic tab, and it stops a running reply.</summary>
    [Fact]
    public void Rewind_ParsesWithItsCount_AndStopsTheReply()
    {
        Assert.Equal((SlashCommand.Rewind, ""), SlashCommands.Parse("/rewind"));
        Assert.Equal((SlashCommand.Rewind, "2"), SlashCommands.Parse(" /REWIND 2 "));
        Assert.Contains("/rewind", SlashCommands.Words);
        Assert.True(SlashCommands.IsBasic(SlashCommands.HelpEntries.Single(e => e.Command == "/rewind")));
        Assert.Equal(MidTurnClass.Cancel, ChatScreen.MidTurnPolicy(SlashCommand.Rewind, ""));
        Assert.Equal(MidTurnClass.Cancel, ChatScreen.MidTurnPolicy(SlashCommand.Rewind, "3"));
    }

    /// <summary>
    /// Any white space ends a command's word, a built-in's as a custom one's (2026-10-31, review P7-4, the user's Option A): a line break after
    /// /compact is its words' start, as a space is.
    /// </summary>
    [Fact]
    public void ALineBreak_EndsABuiltInsWord_AsASpaceDoes()
    {
        Assert.Equal((SlashCommand.Compact, "focus"), SlashCommands.Parse("/compact\nfocus"));
        Assert.Equal((SlashCommand.Compact, "focus"), SlashCommands.Parse("/compact\tfocus"));
        Assert.Equal((SlashCommand.Custom, "x\ny"), SlashCommands.Parse("/review\nx\ny", word => word == "/review"));
        Assert.Equal("/foo", SlashCommands.FirstWord("  /foo\nbar"));
        Assert.Equal("Command /compact: focus", ChatScreen.CommandLogLine(SlashCommand.Compact, "/compact\nfocus"));
    }
}
