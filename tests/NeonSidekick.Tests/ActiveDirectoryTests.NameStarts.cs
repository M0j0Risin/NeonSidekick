using NeonSidekick.ActiveDirectory;
using NeonSidekick.Llm.Tools;

namespace NeonSidekick.Tests;

/// <summary>
/// The name search by its start (2026-11-30, the user's ask: a last-name search bogged down a large domain): each word starts a first, last,
/// display or account name, through the directory's indexes; <c>match: contains</c> keeps the old search inside the text; the four name fields;
/// close matches for a user or an account nothing names exactly; the user card's name parts.
/// </summary>
public sealed partial class ActiveDirectoryTests
{
    private const string JohnSmith = "CN=John Smith,OU=Staff," + Base;
    private const string JaneSmith = "CN=Jane Smith,OU=Staff," + Base;

    /// <summary>Two Smiths with their name parts beside the fixture's users (who have none).</summary>
    private void Names()
    {
        _system.Add(JohnSmith, ("objectClass", "user"), ("sAMAccountName", "jsmith"), ("displayName", "John Smith"), ("givenName", "John"), ("sn", "Smith"),
            ("middleName", "Quincy"), ("initials", "Q"), ("userAccountControl", "512"), ("description", "The smith's notes"));
        _system.Add(JaneSmith, ("objectClass", "user"), ("sAMAccountName", "jasmith"), ("displayName", "Jane Smith"), ("givenName", "Jane"), ("sn", "Smith"), ("userAccountControl", "512"));
    }

    // ── The filters (pure) ──────────────────────────────────────────────────

    [Fact]
    public void NameStarts_EachWordStartsOneOfFourNames_ThePhraseToo_NothingInside()
    {
        Assert.Equal("(&" + LdapFilter.KindTerm(null) + "(|(givenName=smi*)(sn=smi*)(displayName=smi*)(sAMAccountName=smi*)))", LdapFilter.NameStarts("smi"));
        string two = LdapFilter.NameStarts("john smi");
        Assert.Equal("(&" + LdapFilter.KindTerm(null) + "(|(&(|(givenName=john*)(sn=john*)(displayName=john*)(sAMAccountName=john*))(|(givenName=smi*)(sn=smi*)(displayName=smi*)(sAMAccountName=smi*)))"
            + "(displayName=john smi*)(sAMAccountName=john smi*)))", two);
        foreach (string filter in new[] { LdapFilter.NameStarts("smi"), two, LdapFilter.NameStarts("Smith, John", "group") })
        {
            Assert.DoesNotContain("=*", filter);           // no medial substring: an index answers it
            Assert.DoesNotContain("description", filter);
            Assert.DoesNotContain("mail", filter);
        }

        Assert.Equal(["Smith", "John"], LdapFilter.NameWords("Smith,  John "));
        Assert.Equal(["Smith", "John"], LdapFilter.NameWords("Smith,John"));
        Assert.Empty(LdapFilter.NameWords(" , ,"));
        Assert.StartsWith("(&(objectCategory=group)(|", LdapFilter.NameStarts("domain admins", "group"));
        Assert.Contains(@"(sn=o\2ab\28*)", LdapFilter.NameStarts("o*b("));   // escaped: the only * is the trailing one
        Assert.Throws<ArgumentException>(() => LdapFilter.NameStarts(" , "));
        Assert.Equal("(&(&" + LdapFilter.Users + ")(sn=Jon*))", LdapFilter.FieldStarts("user", "sn", " Jon "));
    }

    [Fact]
    public void FindProblem_TheMatchTheWordsAndScanFrom()
    {
        Assert.Equal(DirectoryText.BadChoice("match", "bogus", DirectoryQueries.MatchChoices), DirectoryQueries.FindProblem("name", false, "x", null, null, null, false, "bogus"));
        Assert.Equal(DirectoryText.NotTaken("match", "locked", DirectoryQueries.MatchKinds), DirectoryQueries.FindProblem("locked", false, null, null, null, null, false, "contains"));
        Assert.Null(DirectoryQueries.FindProblem("name", false, "x", null, null, null, false, "contains"));
        Assert.Equal(DirectoryText.WordsNeeded("name"), DirectoryQueries.FindProblem("name", false, " , ", null, null, null, false));
        Assert.Equal(DirectoryText.WordsNeeded("field"), DirectoryQueries.FindProblem("field", false, ",", null, "last_name", null, false));
        Assert.Equal(DirectoryText.TooManyWords(DirectoryLimits.MaxNameWords), DirectoryQueries.FindProblem("name", false, "a b c d e f g h i", null, null, null, false));
        Assert.Null(DirectoryQueries.FindProblem("name", false, "a b c d e f g h", null, null, null, false));
        Assert.Equal(DirectoryText.ScanFromNeedsContains, DirectoryQueries.FindProblem("name", false, "x", null, null, null, true, scanFromGiven: true));
        Assert.Null(DirectoryQueries.FindProblem("name", false, "x", null, null, null, true, "contains", scanFromGiven: true));
        Assert.Null(DirectoryQueries.FindProblem("name", false, "x", "ou", null, null, true, scanFromGiven: true));   // an OU's search still scans
        Assert.Equal(DirectoryText.ScanFromNeedsContains, DirectoryQueries.FindProblem("field", false, "x", null, "first_name", null, true, scanFromGiven: true));
        Assert.Null(DirectoryQueries.FindProblem("field", false, "x", null, "title", null, true, scanFromGiven: true));
        Assert.Null(DirectoryQueries.FindProblem("field", false, "x", "contact", "middle_name", null, true));   // the name fields on a redacted domain
        Assert.Contains("match=contains, scan_from=5000", DirectoryText.NextScan(new FindOptions("name", 0, "x", 50, Contains: true), 5000));
        Assert.DoesNotContain("match=", DirectoryText.NextScan(new FindOptions("field", 0, "x", 50, Field: "title"), 5000));
    }

    // ── Over the fake ───────────────────────────────────────────────────────

    [Fact]
    public void FindName_ByTheStart_OfAFirstLastDisplayOrAccountName()
    {
        Names();
        string smi = Model(FindOf(new FindOptions("name", 0, "smi", 50)));
        Assert.StartsWith("names starting with \"smi\" in lab.example: 2\n", smi);
        Assert.Contains("⟪jsmith⟫", smi);
        Assert.Contains("⟪jasmith⟫", smi);
        Assert.DoesNotContain("⟪alice⟫", smi);   // Alice Smith has no sn here, and no name of hers starts with smi

        string john = Model(FindOf(new FindOptions("name", 0, "john smi", 50)));
        Assert.Contains("⟪jsmith⟫", john);
        Assert.DoesNotContain("⟪jasmith⟫", john);
        Assert.Equal(john.Replace("john smi", "smith, john", StringComparison.Ordinal), Model(FindOf(new FindOptions("name", 0, "smith, john", 50))));

        // One search (no description scan on this redacted source), no medial substring, and only the names read.
        _system.Filters.Clear();
        _system.AttributeLists.Clear();
        FindOf(new FindOptions("name", 0, "smi", 50));
        string sent = Assert.Single(_system.Filters, f => f.Contains("smi", StringComparison.Ordinal));
        Assert.DoesNotContain("=*", sent);
        Assert.DoesNotContain("description", sent);
        Assert.DoesNotContain("memberOf", _system.AttributeLists[_system.Filters.IndexOf(sent)]);
        Assert.Equal(AdAttributes.NameRow, _system.AttributeLists[_system.Filters.IndexOf(sent)]);

        // match: contains keeps the old search inside the text.
        _system.Filters.Clear();
        string inside = Model(FindOf(new FindOptions("name", 0, "mit", 50, Contains: true)));
        Assert.Contains(LdapFilter.NameContains("mit", null, descriptions: false), _system.Filters);
        Assert.Contains("⟪jsmith⟫", inside);
        Assert.StartsWith("names holding \"mit\"", inside);
        Assert.Contains(DirectoryText.NothingStarts("mit"), Model(FindOf(new FindOptions("name", 0, "mit", 50))));
    }

    [Fact]
    public void FindField_TheNameFields_ByTheirStart_OnTheServer()
    {
        Names();
        _system.Filters.Clear();
        var last = FindOf(new FindOptions("field", 0, "Smi", 50, Field: "last_name"));
        string text = Model(last);
        Assert.StartsWith("users whose last_name starts with \"Smi\" in lab.example: 2\n", text);
        Assert.Contains("⟪John Smith⟫  ⟪Smith⟫", text);
        Assert.Contains(LdapFilter.FieldStarts("user", "sn", "Smi"), _system.Filters);   // redacted, yet on the server: a name is no free text
        Assert.Contains("⟪jsmith⟫", Model(FindOf(new FindOptions("field", 0, "Qu", 50, Field: "middle_name"))));
        Assert.Contains("⟪jsmith⟫", Model(FindOf(new FindOptions("field", 0, "Q", 50, Field: "initials"))));
        Assert.Contains("⟪jasmith⟫", Model(FindOf(new FindOptions("field", 0, "ane", 50, Field: "first_name", Contains: true))));
        Assert.DoesNotContain("⟪jasmith⟫", Model(FindOf(new FindOptions("field", 0, "ane", 50, Field: "first_name"))));
    }

    [Fact]
    public async Task FindTool_AComma_IsRefused_BeforeAnySearch_AndMatchReachesTheFind()
    {
        Names();
        var tool = new AdFindTool(Access());
        _system.Filters.Clear();
        Assert.Equal(DirectoryText.WordsNeeded("name"), await Call(tool, (AdFindTool.KindArgument, "name"), (AdFindTool.WordsArgument, ",")));
        Assert.Equal(DirectoryText.BadChoice("match", "fuzzy", DirectoryQueries.MatchChoices), await Call(tool, (AdFindTool.KindArgument, "name"), (AdFindTool.WordsArgument, "x"), (AdFindTool.MatchArgument, "fuzzy")));
        Assert.Equal(DirectoryText.ScanFromNeedsContains, await Call(tool, (AdFindTool.KindArgument, "name"), (AdFindTool.WordsArgument, "x"), (AdFindTool.ScanFromArgument, 5000)));
        Assert.Empty(_system.Filters);

        Assert.Contains("⟪jsmith⟫", await Call(tool, (AdFindTool.KindArgument, "name"), (AdFindTool.WordsArgument, "smit")));
        Assert.Contains("⟪jsmith⟫", await Call(tool, (AdFindTool.KindArgument, "name"), (AdFindTool.WordsArgument, "mith"), (AdFindTool.MatchArgument, "Contains")));
    }

    [Fact]
    public void User_NoExactMatch_ListsCloseMatches_ByNameStart()
    {
        Names();
        var source = Source();
        var near = Run(s => DirectoryQueries.UserAnswer(s, source, "smit", _time.GetUtcNow(), TimeZoneInfo.Utc));
        Assert.True(near.Failed);
        Assert.StartsWith("Error: no user named 'smit' in " + source.Where + "; close matches by name start:\n  ", near.Error);
        Assert.Equal(2, near.Candidates!.Rows.Count);
        Assert.Equal(DirectoryText.NearTitle("smit", 2), near.CandidatesTitle);
        Assert.Contains(near.Candidates.Rows, r => r.Target!.Dn == JohnSmith);

        Assert.Equal(DirectoryText.NotFound("user", "zzz", source.Where), Run(s => DirectoryQueries.UserAnswer(s, source, "zzz", _time.GetUtcNow(), TimeZoneInfo.Utc)).Error);
        var exactForm = Run(s => DirectoryQueries.UserAnswer(s, source, @"LAB\smit", _time.GetUtcNow(), TimeZoneInfo.Utc));
        Assert.Equal(DirectoryText.NotFound("user", @"LAB\smit", source.Where), exactForm.Error);
        Assert.Null(exactForm.Candidates);

        // Past the candidates' cap: the first twenty, and the error says so.
        for (int i = 0; i < DirectoryQueries.MaxCandidates + 1; i++)
        {
            _system.Add($"CN=Test {i},OU=Staff," + Base, ("objectClass", "user"), ("sAMAccountName", "tuser" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)), ("userAccountControl", "512"));
        }

        var many = Run(s => DirectoryQueries.UserAnswer(s, source, "tuse", _time.GetUtcNow(), TimeZoneInfo.Utc));
        Assert.Contains("(the first " + DirectoryQueries.MaxCandidates.ToString(System.Globalization.CultureInfo.InvariantCulture) + " listed)", Model(many));
        Assert.Equal(DirectoryQueries.MaxCandidates, many.Candidates!.Rows.Count);
    }

    [Fact]
    public void MemberOf_NoExactMatch_ListsCloseMatches_TheGroupsToo()
    {
        Names();
        var source = Source();
        var near = Run(s => DirectoryQueries.MemberOfAnswer(s, source, "jsmi", null, false, 50, TimeZoneInfo.Utc));
        Assert.StartsWith("Error: no account named 'jsmi' in " + source.Where + "; close matches by name start:", near.Error);
        Assert.Single(near.Candidates!.Rows);
        var group = Run(s => DirectoryQueries.MemberOfAnswer(s, source, "Op", "group", false, 50, TimeZoneInfo.Utc));
        Assert.Contains(group.Candidates!.Rows, r => r.Target!.Dn == Ops);
    }

    [Fact]
    public void UserCard_TheNameParts_OnlyThoseSet()
    {
        Names();
        var source = Source();
        string Parts(string name) => Run(s => DirectoryQueries.UserAnswer(s, source, name, _time.GetUtcNow(), TimeZoneInfo.Utc)).Fields.SingleOrDefault(f => f.Label == DirectoryText.NamePartsLabel)?.Value ?? "";
        Assert.Equal("first ⟪John⟫ · middle ⟪Quincy⟫ · initials ⟪Q⟫ · last ⟪Smith⟫", Parts("jsmith"));
        Assert.Equal("first ⟪Jane⟫ · last ⟪Smith⟫", Parts("jasmith"));
        Assert.Equal("", Parts("alice"));   // none set: no line
    }

    [Fact]
    public void Command_Match_OnFindAndBareWords_TheWordsAndTheCompletion()
    {
        DirectoryCommandArgs Args(string line) => DirectoryCommand.Parse(line).Args!;
        Assert.True(Args("find name smi match:contains").Contains);
        Assert.False(Args("find name smi").Contains);
        Assert.Equal(("name", "smi", true), (Args("smi match:contains").Verb, Args("smi match:contains").Argument, Args("smi match:contains").Contains));
        Assert.Equal(DirectoryCommand.KeyNotTaken("match", "user"), DirectoryCommand.Parse("user bob match:contains").Error);
        Assert.Contains("takes no match", DirectoryCommand.Parse("find locked match:contains").Error);
        Assert.Contains("match 'bogus' is not", DirectoryCommand.Parse("smi match:bogus").Error);
        Assert.Contains("needs words", DirectoryCommand.Parse("find name ,").Error);

        Assert.Equal("the accounts whose names start with \"smi\"", DirectoryCommand.Describe(Args("smi")));
        Assert.Equal("the accounts whose names hold \"smi\"", DirectoryCommand.Describe(Args("smi match:contains")));
        Assert.Equal("the OUs whose names hold \"eng\"", DirectoryCommand.Describe(Args("find name eng type:ou")));
        Assert.Equal("the users whose last_name starts with \"Smi\"", DirectoryCommand.Describe(Args("find field Smi field:last_name")));
        Assert.Equal("the users whose title holds \"lead\"", DirectoryCommand.Describe(Args("find field lead field:title")));
        Assert.EndsWith(" contains", DirectoryCommand.Question(Args("find name smi match:contains")));

        Assert.Contains("find name smi match:", DirectoryCommand.Complete("find name smi ma", ["lab"]).Select(c => c.Text));
        Assert.Contains("find name smi match:contains", DirectoryCommand.Complete("find name smi match:c", ["lab"]).Select(c => c.Text));
        Assert.Contains("smi match:contains", DirectoryCommand.Complete("smi match:c", ["lab"]).Select(c => c.Text));
        Assert.Contains("find field smi field:last_name", DirectoryCommand.Complete("find field smi field:la", ["lab"]).Select(c => c.Text));
    }

    [Fact]
    public void TheMatchEnum_IsTheChoices_AndTheNameFieldsAreFields()
    {
        var find = new AdFindTool(Access());
        Assert.Equal(DirectoryQueries.MatchChoices, find.JsonSchema.GetProperty("properties").GetProperty(AdFindTool.MatchArgument).GetProperty("enum").EnumerateArray().Select(e => e.GetString()!).ToList());
        Assert.All(AdAttributes.NameFields, f => Assert.Contains(f, DirectoryQueries.FieldNames));
        Assert.All(AdAttributes.NameFields, f => Assert.Contains(f, DirectoryQueries.FieldsFor("contact")));
        Assert.Equal(["description"], DirectoryQueries.FieldsFor("group"));
    }
}
