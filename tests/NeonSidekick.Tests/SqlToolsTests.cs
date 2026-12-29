using System.Text.Json;
using Microsoft.Extensions.AI;
using NeonSidekick.App;
using NeonSidekick.Llm;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Settings;
using NeonSidekick.Sql;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>
/// The six SQL tools (2026-09-23) without a server: their names, schemas and wording, the arguments they refuse,
/// the gate in front of <c>sql_query</c>, and the outcomes a missing connection or an unreachable one gives.
/// The server's half is <see cref="LiveSqlTests"/>.
/// </summary>
public sealed class SqlToolsTests
{
    private readonly AppSettingsData _settings = new() { SqlTools = true };   // the switch off by default since 2026-09-29
    private SqlCatalog _catalog = SqlCatalog.Empty;
    private readonly IReadOnlyList<AIFunction> _tools;

    public SqlToolsTests()
    {
        _tools = ChatScreen.SqlTools(new SqlAccess(() => _catalog), () => _settings);
    }

    private T Tool<T>() where T : AIFunction => _tools.OfType<T>().Single();

    private static AIFunctionArguments Args(params (string Name, object? Value)[] pairs) => new(pairs.ToDictionary(p => p.Name, p => p.Value));

    private static JsonElement Json(string raw)
    {
        using var document = JsonDocument.Parse(raw);
        return document.RootElement.Clone();
    }

    private async Task<string> Invoke<T>(params (string Name, object? Value)[] pairs) where T : AIFunction => (string)(await Tool<T>().InvokeAsync(Args(pairs)))!;

    /// <summary>A connection to a named pipe nobody serves: the connect fails fast, the way a stopped server does.</summary>
    private static SqlNamedConnection Unreachable(string name) =>
        new(name, new SqlConnectionConfig { Server = @"np:\\.\pipe\neonsidekick-test-" + Guid.NewGuid().ToString("N") + @"\sql\query", Database = "Sales", Auth = "windows", ConnectTimeoutSeconds = 1, Encrypt = "optional" }, "test");

    [Fact]
    public void Names_Schemas_AndDescriptions_ArePinned()
    {
        Assert.Equal(SqlToolNames.WithExecute, _tools.Select(t => t.Name));
        Assert.Equal(SqlToolNames.WithExecute.Order(StringComparer.Ordinal), ChatScreen.SqlToolNames.Order(StringComparer.Ordinal));
        foreach (var tool in _tools)
        {
            Assert.Equal("object", tool.JsonSchema.GetProperty("type").GetString());
            Assert.False(string.IsNullOrWhiteSpace(tool.Description));
        }

        static string[] Properties(AIFunction tool) => tool.JsonSchema.GetProperty("properties").EnumerateObject().Select(p => p.Name).ToArray();
        static string[] Required(AIFunction tool) => tool.JsonSchema.TryGetProperty("required", out var r) ? r.EnumerateArray().Select(e => e.GetString()!).ToArray() : [];
        Assert.Empty(Properties(Tool<SqlConnectionsTool>()));
        Assert.Equal(["connection", "schema", "pattern"], Properties(Tool<SqlTablesTool>()));
        Assert.Equal(["table", "connection"], Properties(Tool<SqlDescribeTool>()));
        Assert.Equal(["table"], Required(Tool<SqlDescribeTool>()));
        Assert.Equal(["connection", "table"], Properties(Tool<SqlRelationshipsTool>()));
        Assert.Equal(["pattern", "connection", "schema"], Properties(Tool<SqlColumnsTool>()));
        Assert.Equal(["pattern"], Required(Tool<SqlColumnsTool>()));
        Assert.Equal(["connection", "table", "schema", "missing"], Properties(Tool<SqlIndexesTool>()));
        Assert.Empty(Required(Tool<SqlIndexesTool>()));
        Assert.Equal("boolean", Tool<SqlIndexesTool>().JsonSchema.GetProperty("properties").GetProperty("missing").GetProperty("type").GetString());
        Assert.Equal(["sql", "connection", "params", "max_rows"], Properties(Tool<SqlQueryTool>()));   // no save root here: to, sheet and overwrite are offered only while one is open (2026-10-29, review P1-20)
        Assert.Equal(["sql", "connection", "params", "max_rows"], Properties(Tool<SqlExecuteTool>()));
        Assert.Equal(["sql"], Required(Tool<SqlQueryTool>()));
        Assert.Equal("object", Tool<SqlQueryTool>().JsonSchema.GetProperty("properties").GetProperty("params").GetProperty("type").GetString());
    }

    [Fact]
    public async Task WithNoConnection_EveryServerTool_SaysHowToAddOne()
    {
        Assert.Equal(SqlText.NoConnections, await Invoke<SqlConnectionsTool>());
        Assert.Equal(SqlText.NoConnections, await Invoke<SqlTablesTool>());
        Assert.Equal(SqlText.NoConnections, await Invoke<SqlDescribeTool>(("table", "Sales.Customer")));
        Assert.Equal(SqlText.NoConnections, await Invoke<SqlRelationshipsTool>());
        Assert.Equal(SqlText.NoConnections, await Invoke<SqlColumnsTool>(("pattern", "Email")));
        Assert.Equal(SqlText.NoConnections, await Invoke<SqlIndexesTool>());
        Assert.Equal(SqlText.NoConnections, await Invoke<SqlIndexesTool>(("table", "Sales.Customer")));
        Assert.Equal(SqlText.NoConnections, await Invoke<SqlQueryTool>(("sql", "SELECT 1")));
    }

    [WindowsFact]
    public async Task AnUnknownConnection_ListsTheNames_AndAnUnreachableOne_IsAConnectError()
    {
        _catalog = new SqlCatalog([Unreachable("down"), Unreachable("other")], []);

        Assert.Equal(SqlText.UnknownConnection("nope", "down, other"), await Invoke<SqlQueryTool>(("sql", "SELECT 1"), ("connection", "nope")));
        Assert.Equal(SqlText.ConnectionNeeded("down, other"), await Invoke<SqlQueryTool>(("sql", "SELECT 1")));   // two, none named (2026-10-09: no default)
        Assert.Equal(SqlText.ConnectionNeeded("down, other"), await Invoke<SqlTablesTool>());
        string failed = await Invoke<SqlQueryTool>(("sql", "SELECT 1"), ("connection", "down"));
        Assert.StartsWith("Error: could not connect to down: ", failed);
        Assert.Contains("Named Pipes Provider", failed);
        Assert.StartsWith("Error: could not connect to other: ", await Invoke<SqlTablesTool>(("connection", "OTHER")));   // by name, any case
        _catalog = new SqlCatalog([Unreachable("other")], []);
        Assert.StartsWith("Error: could not connect to other: ", await Invoke<SqlTablesTool>());   // the only one when none is named
        Assert.StartsWith("Error: could not connect to other: ", await Invoke<SqlDescribeTool>(("table", "t")));
        Assert.StartsWith("Error: could not connect to other: ", await Invoke<SqlRelationshipsTool>(("table", "t")));
        Assert.StartsWith("Error: could not connect to other: ", await Invoke<SqlColumnsTool>(("pattern", "Email")));
        Assert.StartsWith("Error: could not connect to other: ", await Invoke<SqlIndexesTool>(("schema", "Sales"), ("missing", true)));
    }

    /// <summary>
    /// The Unix twin of <see cref="AnUnknownConnection_ListsTheNames_AndAnUnreachableOne_IsAConnectError"/> (2026-10-06, the macOS
    /// build): SqlClient has no named pipes off Windows, and such a server is a connect error like any other, not a throw out of
    /// the tool (<c>SqlAccess.IsUnsupportedHere</c>); a closed loopback port is the unreachable server there.
    /// </summary>
    [UnixFact]
    public async Task AnUnknownConnection_IsAConnectError_AndANamedPipeOffWindowsToo()
    {
        _catalog = new SqlCatalog([Unreachable("down"), new SqlNamedConnection("closed", new SqlConnectionConfig { Server = "tcp:127.0.0.1,1", Database = "Sales", Auth = "windows", ConnectTimeoutSeconds = 1, Encrypt = "optional" }, "test")], []);

        Assert.Equal(SqlText.UnknownConnection("nope", "down, closed"), await Invoke<SqlQueryTool>(("sql", "SELECT 1"), ("connection", "nope")));
        Assert.Equal(SqlText.ConnectionNeeded("down, closed"), await Invoke<SqlQueryTool>(("sql", "SELECT 1")));   // two, none named
        Assert.StartsWith("Error: could not connect to down: ", await Invoke<SqlTablesTool>(("connection", "DOWN")));
        Assert.StartsWith("Error: could not connect to closed: ", await Invoke<SqlQueryTool>(("sql", "SELECT 1"), ("connection", "closed")));
        _catalog = _catalog.Offered(["closed"]);
        Assert.StartsWith("Error: could not connect to closed: ", await Invoke<SqlTablesTool>());   // the only one offered
    }

    [WindowsFact]
    public async Task ARunAsConnection_SignsInUnderItsToken_AndAMissingPassword_NamesTheFix()
    {
        string target = "NeonSidekick.Tests/" + Guid.NewGuid().ToString("N");
        string pipe = @"np:\\.\pipe\neonsidekick-test-" + Guid.NewGuid().ToString("N") + @"\sql\query";
        var runas = new SqlConnectionConfig { Server = pipe, Database = "Reports", Auth = "runas", User = @"NEONSIDEKICK-TEST\nobody", PasswordStore = "credman", Credential = target, ConnectTimeoutSeconds = 1, Encrypt = "optional" };
        _catalog = new SqlCatalog([new SqlNamedConnection("prod", runas, "test")], []);
        try
        {
            Assert.Equal(SqlText.ConnectFailed("prod", SqlText.NoCredential(target)), await Invoke<SqlQueryTool>(("sql", "SELECT SUSER_SNAME()")));

            // With the password there, the netonly token is made and the open runs under it: the pipe nobody serves answers as it would for anyone.
            WindowsCredentials.WriteGeneric(target, runas.User!, "x");
            string failed = await Invoke<SqlQueryTool>(("sql", "SELECT SUSER_SNAME()"));
            Assert.StartsWith("Error: could not connect to prod: ", failed);
            Assert.Contains("Named Pipes Provider", failed);
            Assert.Contains("- prod: " + pipe + " / Reports, windows sign-in as NEONSIDEKICK-TEST\\nobody (runas)", await Invoke<SqlConnectionsTool>());
        }
        finally
        {
            WindowsCredentials.DeleteGeneric(target);
        }

        _catalog = new SqlCatalog([new SqlNamedConnection("bare", new SqlConnectionConfig { Server = pipe, Database = "Reports", User = "sa" }, "test")], []);
        Assert.Equal(SqlText.ConnectFailed("bare", SqlText.NoPassword("bare")), await Invoke<SqlQueryTool>(("sql", "SELECT 1")));
    }

    /// <summary>
    /// A Mac's runas (2026-10-11, <see cref="KerberosSignIn"/>): a missing password names the fix as on Windows; a <c>DOMAIN\name</c>
    /// loads but is refused at the connect with the form a Mac needs, before any Kerberos; a <c>name@REALM</c> goes on to the open
    /// (a closed port fails it before the sign-in, so no KDC is asked); the listing says it is a Kerberos sign-in.
    /// </summary>
    [MacFact]
    public async Task OnAMac_ARunAsConnection_NeedsNameAtRealm_AndAMissingPassword_NamesTheFix()
    {
        string target = "NeonSidekick.Tests/" + Guid.NewGuid().ToString("N");
        var runas = new SqlConnectionConfig { Server = "tcp:127.0.0.1,1", Database = "Reports", Auth = "runas", User = @"NEONSIDEKICK-TEST\nobody", PasswordStore = "credman", Credential = target, ConnectTimeoutSeconds = 1, Encrypt = "optional" };
        _catalog = new SqlCatalog([new SqlNamedConnection("prod", runas, "test")], []);
        try
        {
            Assert.Equal(SqlText.ConnectFailed("prod", SqlText.NoCredential(target)), await Invoke<SqlQueryTool>(("sql", "SELECT SUSER_SNAME()")));

            WindowsCredentials.WriteGeneric(target, runas.User!, "x");
            Assert.Equal(SqlText.ConnectFailed("prod", SqlText.RunAsNeedsRealm(@"NEONSIDEKICK-TEST\nobody")), await Invoke<SqlQueryTool>(("sql", "SELECT SUSER_SNAME()")));
            Assert.Contains("- prod: tcp:127.0.0.1,1 / Reports, kerberos sign-in as NEONSIDEKICK-TEST\\nobody (runas)", await Invoke<SqlConnectionsTool>());

            runas.User = "nobody@neonsidekick.test";
            string failed = await Invoke<SqlQueryTool>(("sql", "SELECT SUSER_SNAME()"));
            Assert.StartsWith("Error: could not connect to prod: ", failed);
            Assert.DoesNotContain("Kerberos", failed);
        }
        finally
        {
            WindowsCredentials.DeleteGeneric(target);
        }
    }

    [Fact]
    public async Task TheQueryTool_RefusesWhatTheGateRefuses_AndBadArguments_BeforeAnyConnect()
    {
        _catalog = new SqlCatalog([Unreachable("down")], []);

        Assert.Equal(SqlText.NotOneStatement(2), await Invoke<SqlQueryTool>(("sql", "SELECT 1 DELETE FROM t")));
        Assert.Equal(SqlText.NotASelect("UPDATE"), await Invoke<SqlQueryTool>(("sql", "UPDATE t SET x = 1")));
        Assert.Equal(SqlText.NoSql, await Invoke<SqlQueryTool>());
        Assert.Equal(SqlText.BadMaxRows(1, 100_000), await Invoke<SqlQueryTool>(("sql", "SELECT 1"), ("max_rows", 0)));
        Assert.Equal(SqlText.BadMaxRows(1, 100_000), await Invoke<SqlQueryTool>(("sql", "SELECT 1"), ("max_rows", 100_001)));
        Assert.Equal("Error: max_rows must be 1 to 100000", SqlText.BadMaxRows(1, 100_000));
        // 1000 was the cap until 2026-10-01 (the user's ask): past it the call goes on to connect now.
        Assert.StartsWith("Error: could not connect", await Invoke<SqlQueryTool>(("sql", "SELECT 1"), ("max_rows", 5000)), StringComparison.Ordinal);
        Assert.Equal(ClockText.BadInteger("max_rows", "lots"), await Invoke<SqlQueryTool>(("sql", "SELECT 1"), ("max_rows", "lots")));
        Assert.Equal(SqlText.BadParams("[1,2]"), await Invoke<SqlQueryTool>(("sql", "SELECT 1"), ("params", Json("[1,2]"))));
        Assert.Equal(SqlText.BadParams("5"), await Invoke<SqlQueryTool>(("sql", "SELECT 1"), ("params", Json("5"))));
        Assert.Equal(SqlText.BadParams("""[{"a":1},{"b":2}]"""), await Invoke<SqlQueryTool>(("sql", "SELECT 1"), ("params", Json("""[{"a":1},{"b":2}]"""))));
        Assert.Equal(SqlText.BadParamName("1x"), await Invoke<SqlQueryTool>(("sql", "SELECT 1"), ("params", Json("""{"1x": 1}"""))));
        Assert.Equal(SqlText.BadParamValue("x"), await Invoke<SqlQueryTool>(("sql", "SELECT 1"), ("params", Json("""{"x": [1]}"""))));
        Assert.Equal(SqlText.NoTable, await Invoke<SqlDescribeTool>(("table", "  ")));
        Assert.Equal(SqlText.NoPattern, await Invoke<SqlColumnsTool>());
        Assert.Equal(SqlText.NoPattern, await Invoke<SqlColumnsTool>(("pattern", " ")));
        Assert.Equal(SqlText.BadMissing("maybe"), await Invoke<SqlIndexesTool>(("missing", "maybe")));
    }

    /// <summary>
    /// The lock to the connection's database (2026-10-09, the user's call): a call that still sends <c>database</c> is refused by
    /// every tool, and a name in another database — in the SQL, or as the table a catalog tool is asked about — before any connect.
    /// </summary>
    [Fact]
    public async Task EveryTool_KeepsToTheConnectionsDatabase_BeforeAnyConnect()
    {
        _catalog = new SqlCatalog([Unreachable("down")], []);

        foreach (var tool in _tools)
        {
            Assert.Equal(SqlText.NoDatabaseArgument, (string)(await tool.InvokeAsync(Args(("sql", "SELECT 1"), ("table", "t"), ("pattern", "x"), ("database", "Payroll"))))!);
        }

        Assert.Equal(SqlText.OtherDatabase("Payroll", "Sales"), await Invoke<SqlQueryTool>(("sql", "SELECT * FROM Payroll.dbo.Salaries")));
        Assert.Equal(SqlText.OtherDatabase("master", "Sales"), await Invoke<SqlQueryTool>(("sql", "SELECT name FROM master.sys.objects")));
        Assert.Equal(SqlText.ServerCatalog("sys.databases"), await Invoke<SqlQueryTool>(("sql", "SELECT name FROM sys.databases")));
        Assert.Equal(SqlText.OtherDatabase("Payroll", "Sales"), await Invoke<SqlDescribeTool>(("table", "Payroll.dbo.Salaries")));
        Assert.Equal(SqlText.OtherDatabase("Payroll", "Sales"), await Invoke<SqlIndexesTool>(("table", "[Payroll]..Salaries")));

        // Its own database, written out or not, goes on to connect (and a blank "database" is no argument at all).
        Assert.StartsWith("Error: could not connect to down: ", await Invoke<SqlQueryTool>(("sql", "SELECT * FROM sales.dbo.Orders")), StringComparison.Ordinal);
        Assert.StartsWith("Error: could not connect to down: ", await Invoke<SqlDescribeTool>(("table", "Sales.dbo.Orders"), ("database", " ")), StringComparison.Ordinal);
    }

    [Fact]
    public void Parameters_AreTypedByTheirValues()
    {
        var read = SqlQueryTool.ReadParameters(Json("""{"@id": 43659, "name": "Ken", "price": 3.25, "big": 1e40, "on": true, "off": false, "none": null}"""), out var error);
        Assert.Null(error);
        Assert.Equal(
            [new SqlParameterValue("id", 43659L), new SqlParameterValue("name", "Ken"), new SqlParameterValue("price", 3.25m), new SqlParameterValue("big", 1e40), new SqlParameterValue("on", true), new SqlParameterValue("off", false), new SqlParameterValue("none", null)],
            read!);

        Assert.Equal(System.Data.SqlDbType.BigInt, SqlAccess.Bind(new("id", 5L)).SqlDbType);
        Assert.Equal("@id", SqlAccess.Bind(new("id", 5L)).ParameterName);
        Assert.Equal(4000, SqlAccess.Bind(new("s", "short")).Size);
        Assert.Equal(-1, SqlAccess.Bind(new("s", new string('x', 4001))).Size);
        Assert.Equal(System.Data.SqlDbType.Decimal, SqlAccess.Bind(new("d", 3.25m)).SqlDbType);
        Assert.Equal(System.Data.SqlDbType.Bit, SqlAccess.Bind(new("b", true)).SqlDbType);
        Assert.Equal(System.Data.SqlDbType.Float, SqlAccess.Bind(new("f", 1e40)).SqlDbType);
        Assert.Equal(DBNull.Value, SqlAccess.Bind(new("n", null)).Value);
        Assert.Equal(System.Data.SqlDbType.Int, SqlAccess.Bind(new("i", 7)).SqlDbType);
    }

    [Fact]
    public void ThePercentMention_ListsEachConnection_WithWhereItPoints()
    {
        var catalog = new SqlCatalog(
            [
                new SqlNamedConnection("aw", new SqlConnectionConfig { Server = "127.0.0.1,1433", Database = "AdventureWorks2022", User = "sa", Description = "the sample" }, "test"),
                new SqlNamedConnection("corp", new SqlConnectionConfig { Server = "corp\\inst", Database = "Reports", Auth = "windows" }, "test"),
            ],
            []);

        var items = ChatScreen.SqlChoices(catalog);

        Assert.Equal(["aw", "corp"], items.Select(i => i.Text));
        Assert.Equal(["SQL Server · 127.0.0.1,1433 / AdventureWorks2022 — the sample", "SQL Server · corp\\inst / Reports"], items.Select(i => i.Note));
        Assert.Empty(ChatScreen.SqlChoices(SqlCatalog.Empty));
        Assert.True(new AppSettingsData().DatabasePercentMention);
    }

    [Fact]
    public async Task OnlyTheOfferedConnections_AreReachable_AndTheModelIsToldHowManyAreHidden()
    {
        var all = new SqlCatalog([Unreachable("aw"), Unreachable("prod"), Unreachable("secret")], []);
        Assert.Empty(all.Offered(null).Connections);   // null offers none, as empty does (2026-10-01; it was all)
        Assert.Equal(3, all.Offered(null).Hidden);
        var narrowed = all.Offered([" PROD ", "gone"]);
        Assert.Equal(["prod"], narrowed.Connections.Select(c => c.Name));
        Assert.Equal(2, narrowed.Hidden);
        Assert.Empty(all.Offered([]).Connections);
        Assert.Equal(3, all.Offered([]).Hidden);

        _catalog = narrowed;
        string listing = await Invoke<SqlConnectionsTool>();
        Assert.StartsWith("1 SQL connection (", listing);
        Assert.EndsWith("\n" + SqlText.HiddenConnections(2), listing);
        Assert.DoesNotContain("secret", listing);
        Assert.Equal("2 more connections in sql.json are switched off for this profile (/tools › Databases › SQL).", SqlText.HiddenConnections(2));
        Assert.Equal("1 more connection in sql.json is switched off for this profile (/tools › Databases › SQL).", SqlText.HiddenConnections(1));

        Assert.Equal(SqlText.UnknownConnection("secret", "prod"), await Invoke<SqlQueryTool>(("sql", "SELECT 1"), ("connection", "secret")));
        Assert.StartsWith("Error: could not connect to prod: ", await Invoke<SqlQueryTool>(("sql", "SELECT 1")));   // the only one offered: the hidden ones do not count
        Assert.Equal(["prod"], ChatScreen.SqlChoices(narrowed).Select(i => i.Text));

        var access = new SqlAccess(() => all.Offered([]));
        Assert.False(ChatScreen.SqlOffered(_settings, access));   // nothing offered: no SQL group at all
    }

    [Fact]
    public void AWideResult_CutAtTheDefaultTextCap_ComesBackWhole_UnderARaisedOne()
    {
        // 1000 rows of ~100 characters: the 32,000 default cut it at about a third (the user's report, 2026-10-01).
        var rows = Enumerable.Range(0, 1000).Select(i => new[] { i.ToString(System.Globalization.CultureInfo.InvariantCulture), new string('x', 100) }).ToList();
        var run = new SqlRun(SqlOutcome.Ok, "", "prod", "db", [new SqlGrid(["id", "text"], rows, false)], TimeSpan.Zero);

        string cut = SqlText.Query(run, 1000, SqlTool.ResultChars(new AppSettingsData()));
        Assert.Contains(" fit the text cap; select fewer columns or rows for the rest", cut, StringComparison.Ordinal);
        Assert.DoesNotContain("| 999 |", cut, StringComparison.Ordinal);

        string whole = SqlText.Query(run, 1000, SqlTool.ResultChars(new AppSettingsData { QueryResultMaxChars = 200_000 }));
        Assert.DoesNotContain("fit the text cap", whole, StringComparison.Ordinal);
        Assert.Contains("| 999 |", whole, StringComparison.Ordinal);
    }

    [Fact]
    public void TheCaps_ComeFromTheSettings_Clamped()
    {
        Assert.Equal(100, SqlQueryTool.DefaultRows(new AppSettingsData()));
        Assert.Equal(99_999, SqlQueryTool.DefaultRows(new AppSettingsData { SqlQueryMaxRows = 99_999 }));
        Assert.Equal(100_000, SqlQueryTool.DefaultRows(new AppSettingsData { SqlQueryMaxRows = 999_999 }));
        Assert.Equal(100_000, AppSettingsData.MaxSqlQueryMaxRows);
        Assert.Contains("1 to 100000", Tool<SqlQueryTool>().JsonSchema.GetProperty("properties").GetProperty("max_rows").GetProperty("description").GetString(), StringComparison.Ordinal);

        // SQL query result max chars (2026-10-01; "Query result max chars" until 2026-10-03, the user's ask): the file tools' 32,000 by default, clamped.
        Assert.Equal(32_000, AppSettingsData.DefaultQueryResultMaxChars);
        Assert.Equal(32_000, SqlTool.ResultChars(new AppSettingsData()));
        Assert.Equal(1_000, SqlTool.ResultChars(new AppSettingsData { QueryResultMaxChars = 5 }));
        Assert.Equal(1_000_000, SqlTool.ResultChars(new AppSettingsData { QueryResultMaxChars = int.MaxValue }));
        Assert.Equal(30, SqlTool.TimeoutSeconds(new AppSettingsData()));
        Assert.Equal(1, SqlTool.TimeoutSeconds(new AppSettingsData { SqlQueryTimeoutSeconds = -3 }));
        Assert.Null(SqlTablesTool.LikePattern(" "));
        Assert.Equal("%Order%", SqlTablesTool.LikePattern("Order"));
        Assert.Equal("Sales.%", SqlTablesTool.LikePattern("Sales.*"));
        Assert.Equal("%Sales_Order%", SqlTablesTool.LikePattern("Sales_Order"));   // an underscore alone is a name's, every family's way (2026-10-24, review C12; it was the pattern as written)
    }

    [Fact]
    public void TheGroup_IsOffered_OnlyWithTheSwitchOn_AndAConnection()
    {
        var access = new SqlAccess(() => _catalog);
        Assert.False(ChatScreen.SqlOffered(_settings, access));
        _catalog = new SqlCatalog([Unreachable("aw")], []);
        Assert.True(ChatScreen.SqlOffered(_settings, access));
        _settings.SqlTools = false;
        Assert.False(ChatScreen.SqlOffered(_settings, access));
    }

    [Fact]
    public void TheRule_NamesEveryTool_AndRidesOnlyWithTheGroup()
    {
        Assert.All(SqlToolNames.All, name => Assert.Contains(name, Assistant.SqlRule));
        Assert.StartsWith("The SQL tools read SQL Server (T-SQL: TOP, not LIMIT)", Assistant.SqlRule);
        Assert.Contains(" " + Assistant.SqlRule, Assistant.DefaultRules(markdown: false, tools: true, sql: true));
        Assert.DoesNotContain(Assistant.SqlRule, Assistant.DefaultRules(markdown: false, tools: true));
        Assert.DoesNotContain(Assistant.SqlRule, Assistant.DefaultRules(markdown: false, tools: false, sql: true));
    }
}
