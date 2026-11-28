using System.Text;
using NeonSidekick.Sql;

namespace NeonSidekick.Tests;

/// <summary>
/// The connection managers' splices (2026-11-27): an entry removed with its comma, renamed in its name token, and every entry's sign-in target
/// read without a write. A wrong comma corrupts a user's file, so the comma rules carry most of these.
/// </summary>
public sealed class ConnectionsFileEditTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));

    public ConnectionsFileEditTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private string Write(string text, Encoding? encoding = null)
    {
        string path = Path.Combine(_dir, "sql.json");
        File.WriteAllText(path, text, encoding ?? new UTF8Encoding(false));
        return path;
    }

    private const string Three = """
        {
          // the connections
          "connections": {
            "a": { "server": "s1", "database": "d" },
            "b": {
              // b's own note
              "server": "s2", "database": "d"
            },
            "c": { "server": "s3", "database": "d" }
          }
        }
        """;

    /// <summary>
    /// Every entry in file order, usable or refused (these fixtures sign in no way, so the loader refuses most), after a check that the loader
    /// reads the file itself. The rename test reads them raw (<see cref="RawNames"/>): a load seals what it takes for a plain password.
    /// </summary>
    private static List<string> Names(string path)
    {
        Assert.DoesNotContain(SqlConfigFile.Load(path).Problems, p => p.Name is null);
        return RawNames(path);
    }

    private static List<string> RawNames(string path) => ConnectionsFileEdit.CredentialTargets(path, "connections", "").Entries.Select(e => e.Name).ToList();

    [Fact]
    public void Remove_TheFirst_TheMiddle_TheLast_AndTheOnly_EachLeavesAFileThatLoads()
    {
        string path = Write(Three);
        Assert.Null(ConnectionsFileEdit.RemoveConnection(path, "a"));
        Assert.Equal("""
            {
              // the connections
              "connections": {
                "b": {
                  // b's own note
                  "server": "s2", "database": "d"
                },
                "c": { "server": "s3", "database": "d" }
              }
            }
            """, File.ReadAllText(path));

        path = Write(Three);
        Assert.Null(ConnectionsFileEdit.RemoveConnection(path, "B"));   // any case
        Assert.Equal(["a", "c"], Names(path));
        Assert.DoesNotContain("b's own note", File.ReadAllText(path));   // a comment inside the entry goes with it
        Assert.Contains("// the connections", File.ReadAllText(path));

        path = Write(Three);
        Assert.Null(ConnectionsFileEdit.RemoveConnection(path, "c"));
        Assert.Contains("\"database\": \"d\"\n    }\n  }", File.ReadAllText(path).ReplaceLineEndings("\n"));   // b lost its comma
        Assert.Equal(["a", "b"], Names(path));
        Assert.Null(ConnectionsFileEdit.RemoveConnection(path, "b"));
        Assert.Null(ConnectionsFileEdit.RemoveConnection(path, "a"));
        Assert.Empty(Names(path));
        Assert.Empty(SqlConfigFile.Load(path).Problems);
        Assert.Equal("{\n  // the connections\n  \"connections\": {\n  }\n}", File.ReadAllText(path).ReplaceLineEndings("\n"));
    }

    [Fact]
    public void Remove_KeepsTheCommentAbove_TakesTheOneOnItsLine_PastATrailingComma_AndACommaInAComment()
    {
        string path = Write("""
            {
              "connections": {
                // before a
                "a": { "server": "s1", "database": "d" } /* after a, with a , in it */ ,
                "b": { "server": "s2", "database": "d" }, // b's line
                "c": { "server": "s3", "database": "d" },
              }
            }
            """);

        Assert.Null(ConnectionsFileEdit.RemoveConnection(path, "a"));
        string text = File.ReadAllText(path);
        Assert.Contains("// before a", text);
        Assert.DoesNotContain("/* after a, with a , in it */", text);   // its line's comment is its own (2026-11-28, #88)
        Assert.Equal(["b", "c"], Names(path));

        Assert.Null(ConnectionsFileEdit.RemoveConnection(path, "c"));   // its own trailing comma goes; b keeps its own
        Assert.Equal(["b"], Names(path));
        Assert.Contains("// b's line", File.ReadAllText(path));

        Assert.Null(ConnectionsFileEdit.RemoveConnection(path, "b"));
        Assert.DoesNotContain("// b's line", File.ReadAllText(path));   // a comment on the entry's line goes with it (#88)
        Assert.Empty(Names(path));
        Assert.Empty(SqlConfigFile.Load(path).Problems);
    }

    [Fact]
    public void Remove_OneLine_AndCrlf_AndABom_AndUtf16_KeepTheirShape()
    {
        string path = Write("""{ "connections": { "a": { "server": "s", "database": "d" }, "b": { "server": "t", "database": "d" } } }""");
        Assert.Null(ConnectionsFileEdit.RemoveConnection(path, "b"));
        Assert.Equal("""{ "connections": { "a": { "server": "s", "database": "d" } } }""", File.ReadAllText(path));

        path = Write(Three.ReplaceLineEndings("\r\n"), new UTF8Encoding(true));
        Assert.Null(ConnectionsFileEdit.RemoveConnection(path, "b"));
        byte[] bytes = File.ReadAllBytes(path);
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
        string text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        Assert.DoesNotContain("\n", text.Replace("\r\n", "", StringComparison.Ordinal));   // CRLF throughout
        Assert.Equal(["a", "c"], Names(path));

        path = Write(Three, new UnicodeEncoding(false, true));
        Assert.Null(ConnectionsFileEdit.RemoveConnection(path, "a"));
        Assert.Equal([0xFF, 0xFE], File.ReadAllBytes(path)[..2]);
        Assert.Equal(["b", "c"], Names(path));
    }

    [Fact]
    public void Remove_RefusesAMissingFile_AMissingName_ANameGivenTwice_AndASectionGivenTwice()
    {
        string path = Path.Combine(_dir, "none.json");
        Assert.Equal(SqlText.ConnectionNotInFile("a"), ConnectionsFileEdit.RemoveConnection(path, "a"));

        path = Write(Three);
        Assert.Equal(SqlText.ConnectionNotInFile("zz"), ConnectionsFileEdit.RemoveConnection(path, "zz"));

        const string twice = """{ "connections": { "a": { "server": "s" }, " A ": { "server": "t" } } }""";
        path = Write(twice);
        Assert.Equal(SqlText.ConnectionNamedTwice("a"), ConnectionsFileEdit.RemoveConnection(path, "a"));
        Assert.Equal(twice, File.ReadAllText(path));

        path = Write("""{ "connections": { "a": {} }, "Connections": { "b": {} } }""");
        Assert.Equal(SqlText.SectionTwice("connections"), ConnectionsFileEdit.RemoveConnection(path, "a"));
    }

    [Fact]
    public void Remove_AndRename_WorkOnTheOtherFamiliesSections()
    {
        foreach (string section in new[] { "databases", "shares", "computers", "domains" })
        {
            string path = Write("{\n  \"" + section + "\": {\n    \"x\": { \"k\": 1 },\n    \"y\": { \"k\": 2 }\n  }\n}\n");
            Assert.Null(ConnectionsFileEdit.RenameConnection(path, "y", "z", section, "share"));
            Assert.Null(ConnectionsFileEdit.RemoveConnection(path, "x", section, "share"));
            Assert.Equal("{\n  \"" + section + "\": {\n    \"z\": { \"k\": 2 }\n  }\n}\n", File.ReadAllText(path));
            Assert.Equal(SqlText.ConnectionNotInFile("x", "share"), ConnectionsFileEdit.RemoveConnection(path, "x", section, "share"));
        }
    }

    [Fact]
    public void Rename_SplicesTheNameAlone_KeepingCommentsKeysAndTheSealedPassword()
    {
        string path = Write("""
            {
              "connections": {
                "aw": {
                  // the reports server
                  "server": "s", "database": "d", "password": "dpapi:AQAAAA==", "zzz": 1
                },
                "other": { "server": "t", "database": "d" }
              }
            }
            """);
        string before = File.ReadAllText(path);

        Assert.Null(ConnectionsFileEdit.RenameConnection(path, "aw", "reports \"live\""));
        Assert.Equal(before.Replace("\"aw\"", "\"reports \\\"live\\\"\"", StringComparison.Ordinal), File.ReadAllText(path));
        Assert.Contains("reports \"live\"", RawNames(path));

        Assert.Null(ConnectionsFileEdit.RenameConnection(path, "reports \"live\"", "REPORTS \"LIVE\""));   // a case-only rename goes through
        Assert.Contains("REPORTS \"LIVE\"", RawNames(path));
        Assert.Equal(SqlText.ConnectionAlreadyInFile("Other"), ConnectionsFileEdit.RenameConnection(path, "REPORTS \"LIVE\"", "Other"));
        Assert.Equal(SqlText.ConnectionNotInFile("aw"), ConnectionsFileEdit.RenameConnection(path, "aw", "x"));
        Assert.Contains("dpapi:AQAAAA==", File.ReadAllText(path));
        Assert.Contains("// the reports server", File.ReadAllText(path));
    }

    /// <summary>An entry's own text, re-added under another name or in another file, keeps its comment, its unknown key and its sealed password.</summary>
    [Fact]
    public void EntryValueText_ReAdded_KeepsCommentsUnknownKeysAndThePassword_IndentedAfresh()
    {
        string path = Write("""
            {
              "connections": {
                "aw": {
                  // the reports server
                  "server": "s", "database": "d", "password": "dpapi:AQAAAA==", "zzz": 1
                }
              }
            }
            """.ReplaceLineEndings("\r\n"));

        var (text, trailing, error) = ConnectionsFileEdit.EntryValueText(path, "AW");
        Assert.Null(error);
        Assert.Null(trailing);
        Assert.Equal("{\n  // the reports server\n  \"server\": \"s\", \"database\": \"d\", \"password\": \"dpapi:AQAAAA==\", \"zzz\": 1\n}", text);

        Assert.Null(ConnectionsFileEdit.AddConnection(path, "aw2", text!, "{}"));
        Assert.Equal(["aw", "aw2"], RawNames(path));
        string other = Path.Combine(_dir, "other.json");
        Assert.Null(ConnectionsFileEdit.AddConnection(other, "aw", text!, "{\n  \"connections\": {\n  }\n}\n"));
        Assert.Equal("{\n  \"connections\": {\n    \"aw\": {\n      // the reports server\n      \"server\": \"s\", \"database\": \"d\", \"password\": \"dpapi:AQAAAA==\", \"zzz\": 1\n    }\n  }\n}\n",
            File.ReadAllText(other));
        Assert.Equal(SqlText.ConnectionNotInFile("zz"), ConnectionsFileEdit.EntryValueText(path, "zz").Error);
    }

    [Fact]
    public void CredentialTargets_ReadEveryEntry_UsableRefusedOrTwice_AndAnUnreadableFileIsSaid()
    {
        string path = Write("""
            {
              // a comment
              "connections": {
                "aw": { "server": "s", "database": "d", "passwordStore": "credman" },
                "named": { "server": "s", "Credential": " NeonSidekick/unc/files " },
                "broken": { "server": 5, "credential": "NeonSidekick/sql/x", "CREDENTIAL": "NeonSidekick/sql/y" },
                "blank": { "credential": "  ", "PasswordStore": " CredMan " },
                "aw": { "server": "t", "passwordStore": "credman" },
                "file": { "server": "t", "passwordStore": "file", "password": "dpapi:AQ==" },
                "notAnObject": 3
              }
            }
            """);

        var scan = ConnectionsFileEdit.CredentialTargets(path, "connections", SqlConnectionConfig.CredentialPrefix);

        Assert.Null(scan.Unreadable);
        Assert.Equal(
            [
                ("aw", "NeonSidekick/sql/aw", false), ("named", "NeonSidekick/unc/files", true), ("broken", "NeonSidekick/sql/x", true), ("broken", "NeonSidekick/sql/y", true),
                ("blank", "NeonSidekick/sql/blank", false), ("aw", "NeonSidekick/sql/aw", false), ("file", null, false), ("notAnObject", null, false),
            ],
            scan.Entries);
        Assert.Contains("\"file\": { \"server\": \"t\", \"passwordStore\": \"file\", \"password\": \"dpapi:AQ==\" }", File.ReadAllText(path));   // nothing written

        Assert.Empty(ConnectionsFileEdit.CredentialTargets(Path.Combine(_dir, "none.json"), "connections", "p/").Entries);
        Assert.Null(ConnectionsFileEdit.CredentialTargets(Write("  \n"), "connections", "p/").Unreadable);
        Assert.Equal(path, ConnectionsFileEdit.CredentialTargets(Write("{ \"connections\": { \"a\": "), "connections", "p/").Unreadable);
        Assert.Equal(path, ConnectionsFileEdit.CredentialTargets(Write("{ \"connections\": [] }"), "connections", "p/").Unreadable);
    }
}
