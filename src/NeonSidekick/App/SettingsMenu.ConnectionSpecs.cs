using NeonSidekick.ActiveDirectory;
using NeonSidekick.Computers;
using NeonSidekick.DuckDb;
using NeonSidekick.EventLog;
using NeonSidekick.MySql;
using NeonSidekick.Oracle;
using NeonSidekick.Postgres;
using NeonSidekick.Services;
using NeonSidekick.Settings;
using NeonSidekick.Sql;
using NeonSidekick.Sqlite;
using NeonSidekick.Tasks;
using NeonSidekick.Unc;

namespace NeonSidekick.App;

/// <summary>
/// The eleven families' connection managers (2026-11-27, <c>SettingsMenu.ConnectionManager.cs</c>): each family's files, loader, offered
/// rule, wizard and test handed to the one list. The wizards open on an entry's summary as their add/edit row's pick page did.
/// </summary>
internal sealed partial class SettingsMenu
{
    /// <summary>Every family's manager, in the order of <c>/tools</c>.</summary>
    internal IReadOnlyList<ConnectionManagerSpec> ConnectionManagerSpecs() =>
    [
        SqlManager, OracleManager, MySqlManager, PostgresManager, SqliteManager, DuckDbManager, UncManager, EventLogManager,
        ComputerManager(ServiceWizard), ComputerManager(TaskWizard), DirectoryManager,
    ];

    /// <summary>The manager of <paramref name="field"/>, or null for a field that isn't one.</summary>
    internal ConnectionManagerSpec? ConnectionManagerFor(SettingsField field) => ConnectionManagerSpecs().FirstOrDefault(s => s.Field == field);

    /// <summary>The names of <paramref name="listed"/> a list names (a database family's rule: null offers none).</summary>
    private static IReadOnlySet<string> OfferedOf(IReadOnlyList<string>? names, IReadOnlyList<string> listed) =>
        listed.Where(l => (names ?? []).Any(n => Same(n, l))).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static IReadOnlyList<ConnectionProblem> ProblemsOf(IEnumerable<SqlConfigProblem> problems) =>
        problems.Select(p => new ConnectionProblem(p.Name, p.Reason, p.WholeFile)).ToList();

    /// <summary>The wizards' Name rule (blank, a space; the admin families a colon too), the built-in's name refused with its reason.</summary>
    private static string? WizardNameProblem(string name, bool colon = false, string? reserved = null, string? reservedWhy = null)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return SqlWizardNameRequired;
        }

        if (name.Any(char.IsWhiteSpace) || (colon && name.Contains(':', StringComparison.Ordinal)))
        {
            return SqlWizardNameSpaces;
        }

        return reserved is not null && Same(name, reserved) ? reservedWhy : null;
    }

    private ConnectionManagerSpec SqlManager => new()
    {
        Field = SettingsField.SqlConnectionsOffered,
        Noun = "connection",
        Section = ConnectionsFileEdit.DefaultSection,
        FileName = SqlConfigFile.FileName,
        EmptyText = SqlConfigFile.EmptyText,
        CredentialPrefix = SqlConnectionConfig.CredentialPrefix,
        PathOf = SqlWizardPath,
        Usable = path => SqlConfigFile.Load(path).Connections.Select(c => new ConnectionListed(c.Name, c, SqlText.MentionNote(c))).ToList(),
        Problems = path => ProblemsOf(SqlConfigFile.Load(path).Problems),
        Saved = d => d.SqlConnectionsOffered,
        Write = (d, next) => d.SqlConnectionsOffered = next,
        On = OfferedOf,
        Wizard = (entry, global, ct) => RunSqlWizardAsync(entry is null ? new SqlDraft() : SqlWizardDraftFrom((SqlNamedConnection)entry.Entry, global), ct),
        Test = (entry, global, ct) => SqlWizardTestAsync(SqlWizardDraftFrom((SqlNamedConnection)entry.Entry, global), ct),
        NameProblem = name => WizardNameProblem(name),
    };

    private ConnectionManagerSpec OracleManager => new()
    {
        Field = SettingsField.OracleConnectionsOffered,
        Noun = "connection",
        Section = ConnectionsFileEdit.DefaultSection,
        FileName = OracleConfigFile.FileName,
        EmptyText = OracleConfigFile.EmptyText,
        CredentialPrefix = OracleConnectionConfig.CredentialPrefix,
        PathOf = OracleWizardPath,
        Usable = path => OracleConfigFile.Load(path).Connections.Select(c => new ConnectionListed(c.Name, c, OracleText.MentionNote(c))).ToList(),
        Problems = path => ProblemsOf(OracleConfigFile.Load(path).Problems),
        Saved = d => d.OracleConnectionsOffered,
        Write = (d, next) => d.OracleConnectionsOffered = next,
        On = OfferedOf,
        Wizard = (entry, global, ct) => RunOracleWizardAsync(entry is null ? new OracleDraft() : OracleWizardDraftFrom((OracleNamedConnection)entry.Entry, global), ct),
        Test = (entry, global, ct) => OracleWizardTestAsync(OracleWizardDraftFrom((OracleNamedConnection)entry.Entry, global), ct),
        NameProblem = name => WizardNameProblem(name),
    };

    private ConnectionManagerSpec MySqlManager => new()
    {
        Field = SettingsField.MySqlConnectionsOffered,
        Noun = "connection",
        Section = ConnectionsFileEdit.DefaultSection,
        FileName = MySqlConfigFile.FileName,
        EmptyText = MySqlConfigFile.EmptyText,
        CredentialPrefix = MySqlConnectionConfig.CredentialPrefix,
        PathOf = MySqlWizardPath,
        Usable = path => MySqlConfigFile.Load(path).Connections.Select(c => new ConnectionListed(c.Name, c, MySqlText.MentionNote(c))).ToList(),
        Problems = path => ProblemsOf(MySqlConfigFile.Load(path).Problems),
        Saved = d => d.MySqlConnectionsOffered,
        Write = (d, next) => d.MySqlConnectionsOffered = next,
        On = OfferedOf,
        Wizard = (entry, global, ct) => RunMySqlWizardAsync(entry is null ? new MySqlDraft() : MySqlWizardDraftFrom((MySqlNamedConnection)entry.Entry, global), ct),
        Test = (entry, global, ct) => MySqlWizardTestAsync(MySqlWizardDraftFrom((MySqlNamedConnection)entry.Entry, global), ct),
        NameProblem = name => WizardNameProblem(name),
    };

    private ConnectionManagerSpec PostgresManager => new()
    {
        Field = SettingsField.PostgresConnectionsOffered,
        Noun = "connection",
        Section = ConnectionsFileEdit.DefaultSection,
        FileName = PostgresConfigFile.FileName,
        EmptyText = PostgresConfigFile.EmptyText,
        CredentialPrefix = PostgresConnectionConfig.CredentialPrefix,
        PathOf = PostgresWizardPath,
        Usable = path => PostgresConfigFile.Load(path).Connections.Select(c => new ConnectionListed(c.Name, c, PostgresText.MentionNote(c))).ToList(),
        Problems = path => ProblemsOf(PostgresConfigFile.Load(path).Problems),
        Saved = d => d.PostgresConnectionsOffered,
        Write = (d, next) => d.PostgresConnectionsOffered = next,
        On = OfferedOf,
        Wizard = (entry, global, ct) => RunPostgresWizardAsync(entry is null ? new PostgresDraft() : PostgresWizardDraftFrom((PostgresNamedConnection)entry.Entry, global), ct),
        Test = (entry, global, ct) => PostgresWizardTestAsync(PostgresWizardDraftFrom((PostgresNamedConnection)entry.Entry, global), ct),
        NameProblem = name => WizardNameProblem(name),
    };

    private ConnectionManagerSpec SqliteManager => new()
    {
        Field = SettingsField.SqliteDatabasesOffered,
        Noun = "database",
        Section = SqliteConfigFile.Section,
        FileName = SqliteConfigFile.FileName,
        EmptyText = SqliteConfigFile.EmptyText,
        PathOf = SqliteWizardPath,
        Usable = path => SqliteConfigFile.Load(path).Databases.Select(d => new ConnectionListed(d.Name, d, SqliteText.MentionNote(d))).ToList(),
        Problems = path => ProblemsOf(SqliteConfigFile.Load(path).Problems),
        Saved = d => d.SqliteDatabasesOffered,
        Write = (d, next) => d.SqliteDatabasesOffered = next,
        On = OfferedOf,
        Wizard = (entry, global, ct) => RunSqliteWizardAsync(entry is null ? new SqliteDraft() : SqliteWizardDraftFrom((SqliteNamedDatabase)entry.Entry, global), ct),
        Test = (entry, global, ct) => SqliteWizardTestAsync(SqliteWizardDraftFrom((SqliteNamedDatabase)entry.Entry, global), ct),
        NameProblem = name => WizardNameProblem(name),
        RewriteForMove = RewriteRelativePath,
    };

    private ConnectionManagerSpec DuckDbManager => new()
    {
        Field = SettingsField.DuckDbDatabasesOffered,
        Noun = "database",
        Section = DuckDbConfigFile.Section,
        FileName = DuckDbConfigFile.FileName,
        EmptyText = DuckDbConfigFile.EmptyText,
        PathOf = DuckDbWizardPath,
        Usable = path => DuckDbConfigFile.Load(path).Databases.Select(d => new ConnectionListed(d.Name, d, DuckDbText.MentionNote(d))).ToList(),
        Problems = path => ProblemsOf(DuckDbConfigFile.Load(path).Problems),
        Saved = d => d.DuckDbDatabasesOffered,
        Write = (d, next) => d.DuckDbDatabasesOffered = next,
        On = OfferedOf,
        Wizard = (entry, global, ct) => RunDuckDbWizardAsync(entry is null ? new DuckDbDraft() : DuckDbWizardDraftFrom((DuckDbNamedDatabase)entry.Entry, global), ct),
        Test = (entry, global, ct) => DuckDbWizardTestAsync(DuckDbWizardDraftFrom((DuckDbNamedDatabase)entry.Entry, global), ct),
        NameProblem = name => WizardNameProblem(name),
        RewriteForMove = RewriteRelativePath,
    };

    private ConnectionManagerSpec UncManager => new()
    {
        Field = SettingsField.UncSharesOffered,
        Noun = UncConfigFile.Noun,
        Section = UncConfigFile.Section,
        FileName = UncConfigFile.FileName,
        EmptyText = UncConfigFile.EmptyText,
        CredentialPrefix = UncShareConfig.CredentialPrefix,
        PathOf = UncWizardPath,
        Usable = path => UncConfigFile.Load(path).Shares.Select(s => new ConnectionListed(s.Name, s, UncText.MentionNote(s))).ToList(),
        Problems = path => ProblemsOf(UncConfigFile.Load(path).Problems),
        Saved = d => d.UncSharesOffered,
        Write = (d, next) => d.UncSharesOffered = next,
        On = OfferedOf,
        Wizard = (entry, global, ct) => RunUncWizardAsync(entry is null ? new UncDraft() : UncWizardDraftFrom((UncNamedShare)entry.Entry, global), ct),
        Test = (entry, global, ct) => UncWizardTestAsync(UncWizardDraftFrom((UncNamedShare)entry.Entry, global), ct),
        NameProblem = name => WizardNameProblem(name),
        RefusedHides = false,
    };

    private ConnectionManagerSpec EventLogManager => new()
    {
        Field = SettingsField.EventLogComputersOffered,
        Noun = EventLogConfigFile.Noun,
        Section = EventLogConfigFile.Section,
        FileName = EventLogConfigFile.FileName,
        EmptyText = EventLogConfigFile.EmptyText,
        CredentialPrefix = EventLogComputerConfig.CredentialPrefix,
        PathOf = EventLogWizardPath,
        Usable = path => EventLogConfigFile.Load(path).Computers.Select(c => new ConnectionListed(c.Name, c, EventLogComputerNote(c))).ToList(),
        Problems = path => ProblemsOf(EventLogConfigFile.Load(path).Problems),
        BuiltIns = [EventLogLocal],
        KeepNames = [EventLogText.LocalName],
        Admin = true,
        Saved = d => d.EventLogComputersOffered,
        Write = (d, next) => d.EventLogComputersOffered = next,
        On = (saved, listed) => OfferedOf(EventLogCatalog.OfferedNames(saved), listed),
        Wizard = (entry, global, ct) => RunEventLogWizardAsync(EventLogDraftOf(entry, global), ct),
        Test = (entry, global, ct) => EventLogWizardTestAsync(EventLogDraftOf(entry, global), ct),
        NameProblem = name => WizardNameProblem(name, colon: true, EventLogText.LocalName, EventLogText.LocalTakesNoHost),
    };

    private static ConnectionListed EventLogLocal
    {
        get
        {
            var local = EventLogCatalog.LocalOnly.Computers[0];
            return new ConnectionListed(local.Name, local, EventLogComputerNote(local));
        }
    }

    /// <summary>An event log draft: a new one, <c>local</c> with no file entry (the File page first), or an entry's.</summary>
    private EventLogDraft EventLogDraftOf(ConnectionListed? entry, bool global) => entry?.Entry switch
    {
        null => new EventLogDraft(),
        EventLogComputer { Source: null } local => EventLogBuiltInDraft(local.Name),
        EventLogComputer named => EventLogWizardDraftFrom(named, global),
        _ => throw new InvalidOperationException("not an event log computer"),
    };

    private ConnectionManagerSpec ComputerManager<TConfig>(ComputerWizardSpec<TConfig> wizard)
        where TConfig : ComputerConfig, new()
    {
        var local = wizard.Family.LocalOnly.Computers[0];
        return new ConnectionManagerSpec
        {
            Field = wizard.OfferedField,
            Noun = ComputerFamily<TConfig>.Noun,
            Section = ComputerFamily<TConfig>.Section,
            FileName = wizard.Family.Info.FileName,
            EmptyText = wizard.Family.EmptyText,
            CredentialPrefix = wizard.Family.Info.CredentialPrefix,
            PathOf = global => ComputerWizardPath(wizard, global),
            Usable = path => wizard.Family.Load(path).Computers.Select(c => new ConnectionListed(c.Name, c, ComputerNote(c))).ToList(),
            Problems = path => ProblemsOf(wizard.Family.Load(path).Problems),
            BuiltIns = [new ConnectionListed(local.Name, local, ComputerNote(local))],
            KeepNames = [ComputerConfig.LocalName],
            Admin = true,
            Saved = d => wizard.Offered(d),
            Write = wizard.SetOffered,
            On = (saved, listed) => OfferedOf(ComputerCatalog<TConfig>.OfferedNames(saved), listed),
            Wizard = (entry, global, ct) => RunComputerWizardAsync(wizard, ComputerDraftOf(wizard, entry, global), ct),
            Test = (entry, global, ct) => ComputerWizardTestAsync(wizard, ComputerDraftOf(wizard, entry, global), ct),
            NameProblem = name => WizardNameProblem(name, colon: true, ComputerConfig.LocalName, ComputerText.LocalTakesNoHost),
        };
    }

    /// <summary>A computer draft: a new one, <c>local</c> with no file entry, or an entry's.</summary>
    private ComputerDraft<TConfig> ComputerDraftOf<TConfig>(ComputerWizardSpec<TConfig> wizard, ConnectionListed? entry, bool global)
        where TConfig : ComputerConfig, new() => entry?.Entry switch
        {
            null => new ComputerDraft<TConfig>(),
            Computer<TConfig> { Source: null } local => ComputerBuiltInDraft(wizard, local.Name),
            Computer<TConfig> named => ComputerWizardDraftFrom(wizard, named, global),
            _ => throw new InvalidOperationException("not a computer"),
        };

    /// <summary><c>local</c> with no file entry (2026-11-28, #66): a built-in draft, stamped as it opens so an untouched one leaves unasked.</summary>
    private static EventLogDraft EventLogBuiltInDraft(string name)
    {
        var draft = new EventLogDraft { Name = name, BuiltIn = true };
        draft.Opened = EventLogWizardStamp(draft);
        return draft;
    }

    /// <summary><c>local</c> with no file entry (2026-11-28, #66), as <see cref="EventLogBuiltInDraft"/>.</summary>
    private static ComputerDraft<TConfig> ComputerBuiltInDraft<TConfig>(ComputerWizardSpec<TConfig> wizard, string name)
        where TConfig : ComputerConfig, new()
    {
        var draft = new ComputerDraft<TConfig> { Name = name, BuiltIn = true };
        draft.Opened = ComputerWizardStamp(wizard, draft);
        return draft;
    }

    private ConnectionManagerSpec DirectoryManager => new()
    {
        Field = SettingsField.DirectoryDomainsOffered,
        Noun = DirectoryConfigFile.Noun,
        Section = DirectoryConfigFile.Section,
        FileName = DirectoryConfigFile.FileName,
        EmptyText = DirectoryConfigFile.EmptyText,
        CredentialPrefix = DirectoryDomainConfig.CredentialPrefix,
        PathOf = DirectoryWizardPath,
        Usable = path => DirectoryConfigFile.Load(path).Domains.Select(d => new ConnectionListed(d.Name, d, DirectoryNote(d))).ToList(),
        Problems = path => ProblemsOf(DirectoryConfigFile.Load(path).Problems),
        BuiltIns = JoinedDomain() is var joined && IsJoined(joined)
            ? [new ConnectionListed(DirectoryText.CurrentName, new DirectoryDomain(DirectoryText.CurrentName, new DirectoryDomainConfig { Domain = joined }), joined!)]
            : [],
        KeepNames = [DirectoryText.CurrentName],   // kept off a domain too (#77)
        Admin = true,
        EditsBuiltIn = false,
        Saved = d => d.DirectoryDomainsOffered,
        Write = (d, next) => d.DirectoryDomainsOffered = next,
        On = (saved, listed) => OfferedOf(DirectoryCatalog.OfferedNames(saved, IsJoined(JoinedDomain())), listed),
        Wizard = (entry, global, ct) => RunDirectoryWizardAsync(entry is null ? new DirectoryDraft() : DirectoryWizardDraftFrom((DirectoryDomain)entry.Entry, global),
            Crumb(QualifiedName(SettingsField.DirectoryDomainsOffered)), ct),
        Test = DirectoryManagerTestAsync,
        NameProblem = name => WizardNameProblem(name, colon: true, DirectoryText.CurrentName, DirectoryText.CurrentReserved),
    };

    /// <summary>A domain's test: <c>current</c> (this PC's own) straight through the test, a file's entry through its draft.</summary>
    private async Task DirectoryManagerTestAsync(ConnectionListed entry, bool global, CancellationToken cancellationToken)
    {
        var domain = (DirectoryDomain)entry.Entry;
        if (domain.Source is not null)
        {
            await DirectoryWizardTestAsync(DirectoryWizardDraftFrom(domain, global), cancellationToken).ConfigureAwait(false);
            return;
        }

        if (TestDirectoryDomain is not { } test)
        {
            Sink.Error(DirectoryText.NoneHereSentence);
            return;
        }

        var (ok, text) = await test(domain, cancellationToken).ConfigureAwait(false);
        if (ok)
        {
            Sink.Notice(text);
        }
        else
        {
            Sink.Error(text);
        }
    }

    /// <summary>An edit's draft of a domain (out of its add/edit row, 2026-11-27): the entry copied without its password, the stored one read.</summary>
    private DirectoryDraft DirectoryWizardDraftFrom(DirectoryDomain named, bool global)
    {
        var draft = new DirectoryDraft
        {
            Global = global,
            Name = named.Name,
            Original = named.Name,
            OriginalTarget = named.Config.IsRunAs && named.Config.InCredentialManager && string.IsNullOrWhiteSpace(named.Config.Credential) ? named.Config.CredentialTarget(named.Name) : null,
            Config = CloneEntry(named.Config, DirectoryJsonContext.Default.DirectoryDomainConfig, x => x.Password = null),
        };
        if (named.Config.IsRunAs)
        {
            draft.Password = StoredPassword(DirectoryConfigFile.ResolvePassword(named));
            draft.PasswordKept = draft.Password.Length > 0;
        }

        draft.Opened = DirectoryWizardStamp(draft);
        return draft;
    }

    /// <summary>An edit's draft of a SQLite database (out of its add/edit row, 2026-11-27).</summary>
    private SqliteDraft SqliteWizardDraftFrom(SqliteNamedDatabase named, bool global)
    {
        var draft = new SqliteDraft { Global = global, Name = named.Name, Original = named.Name, Config = CloneEntry(named.Config, SqliteJsonContext.Default.SqliteDatabaseConfig, _ => { }) };
        draft.Opened = SqliteWizardStamp(draft);
        return draft;
    }

    /// <summary>An edit's draft of a DuckDB database (out of its add/edit row, 2026-11-27).</summary>
    private DuckDbDraft DuckDbWizardDraftFrom(DuckDbNamedDatabase named, bool global)
    {
        var draft = new DuckDbDraft { Global = global, Name = named.Name, Original = named.Name, Config = CloneEntry(named.Config, DuckDbJsonContext.Default.DuckDbDatabaseConfig, _ => { }) };
        draft.Opened = DuckDbWizardStamp(draft);
        return draft;
    }
}
