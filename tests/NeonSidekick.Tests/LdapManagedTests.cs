using System.Globalization;
using System.Formats.Asn1;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using NeonSidekick.ActiveDirectory;
using NeonSidekick.ActiveDirectory.Ldap;
using NeonSidekick.Network;

namespace NeonSidekick.Tests;

/// <summary>
/// The managed LDAP client (2026-10-18, the Mac AD plan's phase 1): the filter codec, the messages against bytes Samba exchanged with
/// Phase 0's spike (the made-up <c>LAB.NEON.TEST</c>, cleartext, the bind's credentials replaced), the framing, SASL GSSAPI's exchange over a
/// fake wrapping layer, and <see cref="ManagedDirectorySystem"/> over a loopback fake server through its internal constructor — the Kerberos
/// name (the one connected to), the KDC check behind the hold, paging and its abandon, limits, deadlines, references, the server leaving — and the read-only pins. Portable: no KDC,
/// no network beyond loopback.
/// </summary>
public sealed class LdapManagedTests
{
    /// <summary>A message Phase 0's spike exchanged with the local <c>samba_ad_dev</c> (<c>LAB.NEON.TEST</c>), by its name in the fixture.</summary>
    private static string Capture(string name) =>
        File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ldap", "samba-phase0.txt")).First(l => l.StartsWith(name + " ", StringComparison.Ordinal)).Split(' ')[1];

    private static int IdOf(byte[] message) => (int)new AsnReader(message, AsnEncodingRules.BER).ReadSequence().ReadInteger();

    // ── The filter codec ─────────────────────────────────────────────────────

    [Fact]
    public void Present_And_Equality_EncodeAsRfc4511Says()
    {
        Assert.Equal("870B6F626A656374436C617373", Convert.ToHexString(LdapFilterCodec.Encode("(objectClass=*)")));
        Assert.Equal("A3150405" + "636F6C6F72" + "040C" + "726564" + "00" + "2A" + "2829" + "5C" + "626C7565", Convert.ToHexString(LdapFilterCodec.Encode(@"(color=red\00\2a\28\29\5cblue)")));
    }

    [Fact]
    public void Substrings_And_Composites_Nest()
    {
        var reader = new AsnReader(LdapFilterCodec.Encode("(&(|(cn=*ann*)(sn=Lee*))(!(mail=*x))(uSNChanged>=5)(uSNChanged<=9)(cn~=ann))"), AsnEncodingRules.BER);
        var and = reader.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 0, true));
        var or = and.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 1, true));
        var any = or.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 4, true));
        Assert.Equal("cn", Encoding.UTF8.GetString(any.ReadOctetString()));
        var parts = any.ReadSequence();
        Assert.Equal("ann", Encoding.UTF8.GetString(parts.ReadOctetString(new Asn1Tag(TagClass.ContextSpecific, 1))));
        Assert.False(parts.HasData);
        var initial = or.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 4, true));
        initial.ReadOctetString();
        Assert.Equal("Lee", Encoding.UTF8.GetString(initial.ReadSequence().ReadOctetString(new Asn1Tag(TagClass.ContextSpecific, 0))));
        var not = and.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 2, true));
        var final = not.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 4, true));
        final.ReadOctetString();
        Assert.Equal("x", Encoding.UTF8.GetString(final.ReadSequence().ReadOctetString(new Asn1Tag(TagClass.ContextSpecific, 2))));
        and.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 5, true));
        and.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 6, true));
        and.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 8, true));
        Assert.False(and.HasData);
    }

    [Fact]
    public void ExtensibleMatch_CarriesRuleAttributeAndValue()
    {
        var match = new AsnReader(LdapFilterCodec.Encode("(userAccountControl:1.2.840.113556.1.4.803:=2)"), AsnEncodingRules.BER).ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 9, true));

        Assert.Equal("1.2.840.113556.1.4.803", Encoding.UTF8.GetString(match.ReadOctetString(new Asn1Tag(TagClass.ContextSpecific, 1))));
        Assert.Equal("userAccountControl", Encoding.UTF8.GetString(match.ReadOctetString(new Asn1Tag(TagClass.ContextSpecific, 2))));
        Assert.Equal("2", Encoding.UTF8.GetString(match.ReadOctetString(new Asn1Tag(TagClass.ContextSpecific, 3))));
        Assert.False(match.HasData);
        Assert.NotEmpty(LdapFilterCodec.Encode("(member:dn:1.2.840.113556.1.4.1941:=CN=x)"));
    }

    [Fact]
    public void ABinaryValue_SurvivesItsEscapes()
    {
        byte[] sid = [1, 5, 0, 0, 0, 0, 0, 5, 21, 0, 0, 0, 0x2A, 0x28, 0x5C, 0xFF];
        string filter = "(objectSid=" + LdapFilter.EscapeBytes(sid) + ")";
        var ava = new AsnReader(LdapFilterCodec.Encode(filter), AsnEncodingRules.BER).ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 3, true));
        ava.ReadOctetString();

        Assert.Equal(sid, ava.ReadOctetString());
    }

    [Theory]
    [InlineData("objectClass=*")]
    [InlineData("(objectClass=*")]
    [InlineData("(&)")]
    [InlineData("(cn=a)(cn=b)")]
    [InlineData(@"(cn=\4)")]
    [InlineData(@"(cn=\zz)")]
    [InlineData("(c n=a)")]
    [InlineData("(cn=a(b)")]
    [InlineData("(cn=a**b)")]
    [InlineData("(:=x)")]
    [InlineData("")]
    public void AMalformedFilter_IsRefusedBeforeSending(string filter)
    {
        var refused = Assert.Throws<DirectoryException>(() => LdapFilterCodec.Encode(filter));
        Assert.Equal(LdapResultCodes.FilterError, refused.Code);
    }

    [Fact]
    public void NestingPastTheLimit_IsRefused()
    {
        string deep = string.Concat(Enumerable.Repeat("(!", LdapFilterCodec.MaxDepth + 2)) + "(cn=a)" + new string(')', LdapFilterCodec.MaxDepth + 2);
        Assert.Throws<DirectoryException>(() => LdapFilterCodec.Encode(deep));
        string fine = string.Concat(Enumerable.Repeat("(!", 10)) + "(cn=a)" + new string(')', 10);
        Assert.NotEmpty(LdapFilterCodec.Encode(fine));
    }

    /// <summary>Every filter the directory queries build encodes: the constants (fragments wrapped in an AND) and each builder with hostile input.</summary>
    [Fact]
    public void EveryFilterTheQueriesBuild_Encodes()
    {
        var constants = typeof(LdapFilter).GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.IsLiteral && f.FieldType == typeof(string)).Select(f => (string)f.GetRawConstantValue()!).ToList();
        Assert.NotEmpty(constants);
        foreach (string constant in constants.Where(c => c.StartsWith('(')))
        {
            Assert.NotEmpty(LdapFilterCodec.Encode("(&" + constant + ")"));
        }

        string hostile = "a*b(c)\\d\0é";
        foreach (string built in new[]
        {
            LdapFilter.UserByName(hostile), LdapFilter.GroupByName(hostile), LdapFilter.ComputerByName(hostile), LdapFilter.NameContains(hostile),
            LdapFilter.NameContains(hostile, "user"), LdapFilter.OsContains(hostile), LdapFilter.OuNamed(hostile), LdapFilter.ByDns(["CN=x,DC=a", "CN=" + hostile]),
            LdapFilter.BySids([[1, 2, 3]]), LdapFilter.PrimaryGroupIn(null, [513, 1104]), LdapFilter.AccountExpiresBetween(1, 2),
            LdapFilter.CreatedSince(null, DateTimeOffset.UnixEpoch), LdapFilter.ByDn(LdapFilter.Groups, "CN=" + hostile),
            LdapFilter.NameStarts(hostile), LdapFilter.NameStarts(hostile + " " + hostile, "contact"), LdapFilter.FieldStarts("user", "sn", hostile),   // 2026-11-30
        })
        {
            Assert.NotEmpty(LdapFilterCodec.Encode(built));
        }
    }

    /// <summary>A name search by its start (2026-11-30) goes out as initial substrings: tag 0 in the SubstringFilter, never any (tag 1).</summary>
    [Fact]
    public void NameStarts_EncodesInitialSubstrings_NoAny()
    {
        byte[] encoded = LdapFilterCodec.Encode(LdapFilter.NameStarts("o'brien jo"));
        Assert.Equal(LdapFilterCodec.Encode("(&" + LdapFilter.KindTerm(null) + "(|(&" + string.Concat(new[] { "o'brien", "jo" }.Select(w =>
            "(|(givenName=" + w + "*)(sn=" + w + "*)(displayName=" + w + "*)(sAMAccountName=" + w + "*))")) + ")(displayName=o'brien jo*)(sAMAccountName=o'brien jo*)))"), encoded);
        byte[] initial = LdapFilterCodec.Encode("(sn=jo*)");
        Assert.Contains((byte)0x80, initial);   // [0] initial
        Assert.DoesNotContain((byte)0x81, initial);   // no [1] any
    }

    // ── The messages ─────────────────────────────────────────────────────────

    /// <summary>The RootDSE request, a bind and a paged search, byte for byte what the spike sent Samba and Samba answered.</summary>
    [Fact]
    public void Requests_AreByteForByteWhatSambaTook()
    {
        byte[] root = Convert.FromHexString(Capture("rootdse-request"));
        byte[] bind = Convert.FromHexString(Capture("bind-request"));
        byte[] paged = Convert.FromHexString(Capture("paged-search-request"));

        Assert.Equal(root, LdapMessages.Search(IdOf(root), "", DirectoryScope.Base, "(objectClass=*)", ["dnsHostName", "defaultNamingContext"], 1000, 30));
        Assert.Equal(bind, LdapMessages.Bind(IdOf(bind), Encoding.ASCII.GetBytes("<sasl credentials>")));
        Assert.Equal(paged, LdapMessages.Search(IdOf(paged), "DC=lab,DC=neon,DC=test", DirectoryScope.Subtree, "(sAMAccountName=*)", ["sAMAccountName", "member;range=0-*"], 1000, 30, pageSize: 2));
    }

    [Fact]
    public void Replies_AreReadAsSambaSentThem()
    {
        var entry = LdapMessages.Read(Convert.FromHexString(Capture("rootdse-entry")));
        var done = LdapMessages.Read(Convert.FromHexString(Capture("rootdse-done")));
        var member = LdapMessages.Read(Convert.FromHexString(Capture("search-entry")));
        var page = LdapMessages.Read(Convert.FromHexString(Capture("search-done")));

        Assert.Equal(LdapOp.SearchResultEntry, entry.Op);
        Assert.Equal("", entry.Dn);
        Assert.Contains(entry.Attributes!, a => a.Name == "dnsHostName" && Encoding.UTF8.GetString(a.Values[0]) == "DC1.lab.neon.test");
        Assert.Equal(LdapOp.SearchResultDone, done.Op);
        Assert.Equal(0, done.ResultCode);
        Assert.Equal("CN=Protected Users,CN=Users,DC=lab,DC=neon,DC=test", member.Dn);
        Assert.Equal(LdapOp.SearchResultDone, page.Op);
        Assert.NotNull(page.Cookie);
        Assert.NotEmpty(page.Cookie!);
    }

    [Fact]
    public void MessageLength_ReadsShortAndLongForms_AndRefusesTheRest()
    {
        Assert.Null(LdapMessages.MessageLength([0x30], 100));
        Assert.Equal(7, LdapMessages.MessageLength([0x30, 0x05], 100));
        Assert.Null(LdapMessages.MessageLength([0x30, 0x82, 0x01], 1000));
        Assert.Equal(4 + 0x0123, LdapMessages.MessageLength([0x30, 0x82, 0x01, 0x23], 1000));
        Assert.Throws<DirectoryException>(() => LdapMessages.MessageLength([0x31, 0x05], 100));
        Assert.Throws<DirectoryException>(() => LdapMessages.MessageLength([0x30, 0x80], 100));
        Assert.Throws<DirectoryException>(() => LdapMessages.MessageLength([0x30, 0x84, 0x7F, 0, 0, 0], 1000));
    }

    [Fact]
    public void AGarbledReply_IsADecodingError_NeverACrash()
    {
        Assert.Equal(LdapResultCodes.DecodingError, Assert.Throws<DirectoryException>(() => LdapMessages.Read(new byte[] { 0x30, 0x03, 0x02, 0x01, 0x01 })).Code);
        Assert.Equal(LdapResultCodes.DecodingError, Assert.Throws<DirectoryException>(() => LdapMessages.Read(new byte[] { 0x30, 0x05, 0x02, 0x01, 0x01, 0x04, 0x00 })).Code);
    }

    /// <summary>
    /// Values past an <see cref="int"/> are decoding errors (2026-10-20, the code review): a five-byte message id threw OverflowException past
    /// every catch, and a five-byte result code shifted its top byte out and read as success.
    /// </summary>
    [Theory]
    [InlineData("300C" + "02050100000000" + "6503" + "0A0100")]   // id 2^32
    [InlineData("3007" + "0201FF" + "6502" + "0A00")]                // id -1 (and an empty code)
    [InlineData("3009" + "020101" + "6504" + "0A0101")]              // short
    [InlineData("3010" + "020101" + "650B" + "0A050100000000" + "04000400")]   // result code 2^32
    public void AnOutOfRangeNumber_IsADecodingError(string hex)
    {
        var refused = Assert.Throws<DirectoryException>(() => LdapMessages.Read(Convert.FromHexString(hex)));
        Assert.Equal(LdapResultCodes.DecodingError, refused.Code);
    }

    [Fact]
    public void AFourByteResultCode_StillReads()
    {
        var reply = LdapMessages.Read(Convert.FromHexString("300F" + "020101" + "650A" + "0A0401000000" + "04000400"));
        Assert.Equal(0x01000000, reply.ResultCode);
    }

    // ── Read-only by construction ───────────────────────────────────────────

    /// <summary>The client writes a bind, a search and an unbind, nothing else: no add, modify, delete, rename, compare or extended request.</summary>
    [Fact]
    public void TheClient_WritesNoChangingOperation()
    {
        var writers = typeof(LdapMessages).GetMethods(BindingFlags.Public | BindingFlags.Static).Where(m => m.ReturnType == typeof(byte[])).Select(m => m.Name).Order().ToList();
        Assert.Equal(["Bind", "Search", "Unbind"], writers);

        string folder = Path.Combine(RepoRoot(), "src", "NeonSidekick", "ActiveDirectory", "Ldap");
        string source = File.ReadAllText(Path.Combine(folder, "LdapMessages.cs"));
        var written = Regex.Matches(source, @"new Asn1Tag\(TagClass\.Application, (\d+)").Select(m => int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)).ToHashSet();
        Assert.Subset(new HashSet<int> { 0, 2, 3 }, written);   // bind, unbind, search; replies are read by their own op
        foreach (string file in Directory.EnumerateFiles(folder, "*.cs").Where(f => !f.EndsWith("LdapMessages.cs", StringComparison.Ordinal)))
        {
            Assert.DoesNotContain("TagClass.Application", File.ReadAllText(file), StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// The connection sends only typed operations (2026-10-20, the code review: a public <c>Send(byte[])</c> let any caller put any LDAP
    /// operation on the wire): its public and internal methods are exactly these, and <see cref="LdapMessages"/>' writers are called from
    /// <c>LdapConnection.cs</c> alone.
    /// </summary>
    [Fact]
    public void TheConnection_SendsOnlyTypedOperations()
    {
        var methods = typeof(LdapConnection).GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Where(m => (m.IsPublic || m.IsAssembly || m.IsFamilyOrAssembly) && !m.IsSpecialName).Select(m => m.Name).Distinct().Order().ToList();
        Assert.Equal(["Bind", "Dispose", "Open", "Receive", "Search", "StartSecurity", "Unbind", "Within"], methods);

        string src = Path.Combine(RepoRoot(), "src", "NeonSidekick");
        foreach (string file in Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories).Where(f => !f.EndsWith("LdapConnection.cs", StringComparison.Ordinal) && !f.EndsWith("LdapMessages.cs", StringComparison.Ordinal)))
        {
            Assert.DoesNotMatch(@"LdapMessages\.(Bind|Search|Unbind)\(", File.ReadAllText(file));
        }
    }

    /// <summary>The app builds the system only through its public constructor; the layer with no cryptography never leaves the smoke.</summary>
    [Fact]
    public void TheApp_UsesOnlyThePublicConstructor()
    {
        string src = Path.Combine(RepoRoot(), "src", "NeonSidekick");
        foreach (string file in Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal)))
        {
            string text = File.ReadAllText(file);
            foreach (Match built in Regex.Matches(text, @"new ManagedDirectorySystem\((.*?)\)"))
            {
                Assert.True(built.Groups[1].Value.Length == 0, file + " builds ManagedDirectorySystem with arguments");
            }

            if (!file.EndsWith("SmokeChecks.Ldap.cs", StringComparison.Ordinal))
            {
                Assert.DoesNotContain("LoopbackSaslLayer", text, StringComparison.Ordinal);
            }
        }
    }

    /// <summary>
    /// LDAPS to a DC whose certificate this machine refuses (2026-10-18, phase 3: Samba's self-signed one read as "did not answer LDAP"): the
    /// system's judgement stands, and the refusal is <see cref="LdapResultCodes.TlsRefused"/> naming what was wrong.
    /// </summary>
    [Fact]
    public async Task Open_Ldaps_AnUntrustedCertificate_IsRefused_SayingWhy()
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=dc9.elsewhere.invalid", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));
        using var made = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        using var certificate = X509CertificateLoader.LoadPkcs12(made.Export(X509ContentType.Pfx), null);
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var server = Task.Run(async () =>
        {
            using var accepted = await listener.AcceptTcpClientAsync();
            using var ssl = new SslStream(accepted.GetStream());
            try
            {
                await ssl.AuthenticateAsServerAsync(certificate);
            }
            catch (Exception ex) when (ex is IOException or System.Security.Authentication.AuthenticationException)
            {
                // the client walked away, as it should
            }
        });

        var refused = Assert.Throws<DirectoryException>(() => LdapConnection.Open("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port, tls: true));
        Assert.Equal(LdapResultCodes.TlsRefused, refused.Code);
        Assert.Equal(DirectoryText.CertificateRefused("127.0.0.1", SslPolicyErrors.RemoteCertificateNameMismatch | SslPolicyErrors.RemoteCertificateChainErrors), refused.Message);
        await server.WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public void CertificateRefused_NamesEachProblem_AndTheSentenceSaysWhatToDo()
    {
        Assert.Equal("it does not name dc1.lab.example, and no authority this machine trusts signed it",
            DirectoryText.CertificateRefused("dc1.lab.example", SslPolicyErrors.RemoteCertificateNameMismatch | SslPolicyErrors.RemoteCertificateChainErrors));
        Assert.Equal("it sent none", DirectoryText.CertificateRefused("x", SslPolicyErrors.RemoteCertificateNotAvailable));
        Assert.Equal("Error: dc1.lab.example:636 answered, but its certificate was refused: it sent none. Trust the DC's certificate authority here (on a Mac, in the Keychain), and name the DC in server as its certificate does.",
            DirectoryErrors.Sentence(LdapResultCodes.TlsRefused, "lab.example", "dc1.lab.example", 636, "reader", "it sent none"));
    }

    /// <summary>The smoke's <c>ad:ldap</c> under the JIT: the loopback bind, RootDSE and two pages (and on a Mac a made-up realm refused).</summary>
    [Fact]
    public void Smoke_ProbeLdapClient_Passes()
    {
        var check = NeonSidekick.App.SmokeChecks.ProbeLdapClient();
        Assert.True(check.Passed, check.Detail);
        Assert.Equal("ad:ldap", check.Name);
        Assert.Contains("2 entries over 2 pages", check.Detail, StringComparison.Ordinal);
    }

    private static string RepoRoot()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "NeonSidekick.slnx")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        return dir ?? throw new InvalidOperationException("the repository root was not found");
    }

    // ── Names, discovery ────────────────────────────────────────────────────

    [Fact]
    public void TheServiceName_IsHostBased_InLowerCase() =>
        Assert.Equal("ldap/dc1.lab.neon.test", NegotiateSaslLayer.ServiceName(" DC1.Lab.Neon.Test. "));

    [Fact]
    public void Candidates_AreTheServerNamed_OrTheDomainsDcs_ThenItsName()
    {
        // Ten DCs: the first eight tried, then the domain's name (2026-11-03: three until then).
        IReadOnlyList<string> Locate(string d) => [.. Enumerable.Range(1, 10).Select(i => "dc" + i.ToString(CultureInfo.InvariantCulture) + ".lab.neon.test")];

        Assert.Equal(["dc9.lab.neon.test"], ManagedDirectorySystem.Candidates(new DirectoryTarget("dc9.lab.neon.test", 389, false, null, "lab.neon.test"), Locate));
        Assert.Equal([.. Locate("").Take(ManagedDirectorySystem.MaxCandidates), "lab.neon.test"], ManagedDirectorySystem.Candidates(new DirectoryTarget("lab.neon.test", 389, false, null, "lab.neon.test"), Locate));
        Assert.Equal(8, ManagedDirectorySystem.MaxCandidates);
        Assert.Equal(["localhost"], ManagedDirectorySystem.Candidates(new DirectoryTarget("localhost", 389, false, null), Locate));
    }

    [Fact]
    public void SrvTargets_AreByPriority_ThenWeight()
    {
        var answers = new List<DnsRecord>
        {
            new("_ldap", DnsWire.Srv, 60, "10 50 389 b.lab.neon.test."),
            new("_ldap", DnsWire.Srv, 60, "0 10 389 c.lab.neon.test."),
            new("_ldap", DnsWire.Srv, 60, "0 90 389 a.lab.neon.test."),
            new("_ldap", DnsWire.Srv, 60, "0 0 389 ."),
            new("_ldap", 1, 60, "10.0.0.1"),
            new("_ldap", DnsWire.Srv, 60, "garbage"),
        };

        Assert.Equal(["a.lab.neon.test", "c.lab.neon.test", "b.lab.neon.test"], ManagedDirectorySystem.SrvTargets(answers));
    }

    // ── SASL GSSAPI over a fake layer ───────────────────────────────────────

    [Theory]
    [InlineData(new byte[] { 7, 0, 0x10, 0 }, false, true, true, SaslSecurity.Confidentiality)]
    [InlineData(new byte[] { 0x7F, 0, 0x10, 0 }, false, true, true, SaslSecurity.Confidentiality)]
    [InlineData(new byte[] { 7, 0, 0x10, 0 }, true, true, true, SaslSecurity.None)]
    public void TheLayerChoice_IsTheStrongestTheContextHas_OrNoneUnderTls(byte[] offer, bool tls, bool signed, bool encrypted, SaslSecurity expected)
    {
        var layer = new FakeLayer { Signed = signed, Encrypted = encrypted };
        Assert.Equal(expected, SaslGssapiExchange.Choose(offer, tls, layer).Security);
    }

    /// <summary>Integrity alone is refused on 389 (2026-10-23, the admin review's L7): sealed, as Windows binds, or nothing.</summary>
    [Theory]
    [InlineData(new byte[] { 7, 0, 0x10, 0 }, true, false)]
    [InlineData(new byte[] { 3, 0, 0x10, 0 }, true, true)]
    public void IntegrityAlone_IsRefusedOn389(byte[] offer, bool signed, bool encrypted)
    {
        var layer = new FakeLayer { Signed = signed, Encrypted = encrypted };
        Assert.Equal(LdapResultCodes.AuthUnknown, Assert.Throws<DirectoryException>(() => SaslGssapiExchange.Choose(offer, false, layer)).Code);
    }

    [Theory]
    [InlineData(new byte[] { 7, 0, 0x10 }, false)]
    [InlineData(new byte[] { 7, 0, 0x10, 0, 0 }, false)]
    [InlineData(new byte[] { 1, 0, 0, 0 }, false)]
    [InlineData(new byte[] { 1, 0, 1, 0 }, false)]
    [InlineData(new byte[] { 6, 0, 1, 0 }, true)]
    public void AnUnacceptableOffer_IsRefused(byte[] offer, bool tls)
    {
        Assert.Throws<DirectoryException>(() => SaslGssapiExchange.Choose(offer, tls, new FakeLayer()));
    }

    [Fact]
    public void TheReply_CarriesTheChoiceAndThisClientsMaximum()
    {
        Assert.Equal([4, 0xFF, 0xFF, 0xFF], SaslGssapiExchange.Reply(SaslSecurity.Confidentiality));
        Assert.Equal([1, 0, 0, 0], SaslGssapiExchange.Reply(SaslSecurity.None));
    }

    /// <summary>The whole exchange and a sealed paged search over a loopback server: two tokens, the offer, the reply, then three pages wrapped.</summary>
    [Fact]
    public async Task AFullBind_ThenPages_OverAWrappedConnection()
    {
        await using var server = FakeLdapServer.Start(async s =>
        {
            await s.ServeBindAsync(offer: [7, 0, 0x10, 0]);
            await s.ServeRootDseAsync(wrapped: true);
            for (int page = 0; page < 3; page++)
            {
                var request = await s.ReadAsync(wrapped: true);
                await s.SendAsync(Replies.Entry(request.Id, "CN=u" + page + ",DC=lab,DC=neon,DC=test", ("sAMAccountName", ["u" + page]), ("member;range=0-1499", ["CN=a", "CN=b"]), ("unicodePwd", ["x"])), wrapped: true);
                await s.SendAsync(Replies.Reference(request.Id), wrapped: true);
                await s.SendAsync(Replies.Done(request.Id, 0, cookie: page < 2 ? [(byte)page, 9] : []), wrapped: true);
            }
        });

        var layer = new FakeLayer { Signed = true, Encrypted = true };
        using var connection = new LdapConnection(server.Connect());
        var (security, maximum) = SaslGssapiExchange.Bind(connection, layer, tls: false);
        connection.StartSecurity(layer, security, maximum);

        Assert.Equal(SaslSecurity.Confidentiality, security);
        Assert.Equal(0x1000, maximum);
        Assert.Equal(2, layer.Steps);
        var session = SessionOver(connection);
        Assert.Equal("DC1.lab.neon.test", session.RootDse().Text("dnsHostName"));
        var results = session.Search("DC=lab,DC=neon,DC=test", DirectoryScope.Subtree, "(objectClass=user)", ["sAMAccountName", "member"], 1000, paged: true);
        Assert.Equal(["u0", "u1", "u2"], results.Entries.Select(e => e.Text("sAMAccountName")));
        Assert.Equal("member;range=0-1499", results.Entries[0].RangedName("member"));
        Assert.Empty(results.Entries[0].Values("unicodePwd"));
        Assert.False(results.Truncated);
        Assert.All(server.WrappedRequests, w => Assert.True(w));
    }

    [Fact]
    public async Task TheFinalBindReply_AndTheNextWrappedBuffer_InOneWrite_AreBothRead()
    {
        await using var server = FakeLdapServer.Start(async s =>
        {
            await s.ServeBindAsync(offer: [7, 0, 0x10, 0], glueRootDse: true);
        });

        var layer = new FakeLayer { Signed = true, Encrypted = true };
        using var connection = new LdapConnection(server.Connect());
        var (security, maximum) = SaslGssapiExchange.Bind(connection, layer, tls: false);
        connection.StartSecurity(layer, security, maximum);

        var reply = connection.Receive();
        Assert.Equal(LdapOp.SearchResultEntry, reply.Op);
    }

    [Fact]
    public async Task AnUnencryptedReply_OnASealedConnection_IsRefused()
    {
        await using var server = FakeLdapServer.Start(async s =>
        {
            await s.ServeBindAsync(offer: [7, 0, 0x10, 0]);
            var request = await s.ReadAsync(wrapped: true);
            await s.SendAsync(Replies.Done(request.Id, 0), wrapped: true, encrypted: false);
        });

        var layer = new FakeLayer { Signed = true, Encrypted = true };
        using var connection = new LdapConnection(server.Connect());
        var (security, maximum) = SaslGssapiExchange.Bind(connection, layer, tls: false);
        connection.StartSecurity(layer, security, maximum);

        var refused = Assert.Throws<DirectoryException>(() => SessionOver(connection).RootDse());
        Assert.Equal(LdapResultCodes.AuthUnknown, refused.Code);
    }

    [Fact]
    public async Task ARefusedBind_KeepsTheServersCode()
    {
        await using var server = FakeLdapServer.Start(async s =>
        {
            var bind = await s.ReadAsync(wrapped: false);
            await s.SendAsync(Replies.Bind(bind.Id, LdapResultCodes.InvalidCredentials, diagnostic: "80090308: LdapErr"), wrapped: false);
        });

        using var connection = new LdapConnection(server.Connect());
        var refused = Assert.Throws<DirectoryException>(() => SaslGssapiExchange.Bind(connection, new FakeLayer(), tls: false));
        Assert.Equal(LdapResultCodes.InvalidCredentials, refused.Code);
        Assert.Contains("80090308", refused.Message, StringComparison.Ordinal);
    }

    // ── The system over the fake server ─────────────────────────────────────

    /// <summary>
    /// The SPN is the name connected to, with no RootDSE read before the bind (2026-10-20, the code review: an unsigned <c>dnsHostName</c> chose
    /// it, so a machine in the middle could name another computer of the domain): the first request the server sees is the bind.
    /// </summary>
    [Fact]
    public async Task Run_SignsInAsTheNameConnectedTo_AndUnbinds()
    {
        await using var server = FakeLdapServer.Start(async s =>
        {
            await s.ServeBindAsync(offer: [7, 0, 0x10, 0]);
            await s.ServeRootDseAsync(wrapped: true, dnsHostName: "evil.lab.neon.test");
            var unbind = await s.ReadAsync(wrapped: true);
            Assert.Equal(2, unbind.Op);
        });

        string? host = null;
        var layer = new FakeLayer { Signed = true, Encrypted = true };
        var system = new ManagedDirectorySystem((_, h, _, _) => { host = h; return layer; }, (_, _) => Kdc(KdcVerdict.KnowsTheAccount), _ => [], (_, _, _, _) => new LdapConnection(server.Connect()));

        string? name = system.Run(new DirectoryTarget("DC1.lab.neon.test", 389, false, null, "lab.neon.test"), s => s.RootDse().Text("dnsHostName"));

        Assert.Equal("evil.lab.neon.test", name);
        Assert.Equal("DC1.lab.neon.test", host);
        Assert.True(layer.Disposed);
        await server.Finished;
    }

    /// <summary>
    /// 2026-11-03, a VPN domain's report: five DCs at one priority, the first three out of reach. The fourth is the one signed in to, and every
    /// DC but the last to try was given the short connect.
    /// </summary>
    [Fact]
    public async Task Run_PastThreeDeadDcs_SignsInToTheFourth_EachTryButTheLastShort()
    {
        await using var server = FakeLdapServer.Start(async s =>
        {
            await s.ServeBindAsync(offer: [7, 0, 0x10, 0]);
        });

        string? host = null;
        var tried = new List<(string Host, TimeSpan Timeout)>();
        var system = new ManagedDirectorySystem((_, h, _, _) => { host = h; return new FakeLayer(); }, (_, _) => Kdc(KdcVerdict.KnowsTheAccount),
            _ => ["dc1.lab.neon.test", "dc2.lab.neon.test", "dc3.lab.neon.test", "dc4.lab.neon.test", "dc5.lab.neon.test"],
            (h, _, _, timeout) =>
            {
                tried.Add((h, timeout));
                return h is "dc1.lab.neon.test" or "dc2.lab.neon.test" or "dc3.lab.neon.test"
                    ? throw new DirectoryException(LdapResultCodes.ConnectError, "closed")
                    : new LdapConnection(server.Connect());
            });

        system.Run(new DirectoryTarget("lab.neon.test", 389, false, null, "lab.neon.test"), _ => 0);

        Assert.Equal("dc4.lab.neon.test", host);
        Assert.Equal(["dc1.lab.neon.test", "dc2.lab.neon.test", "dc3.lab.neon.test", "dc4.lab.neon.test"], tried.Select(t => t.Host));
        Assert.All(tried, t => Assert.Equal(ManagedDirectorySystem.CandidateConnectTimeout, t.Timeout));

        // Alone, a DC gets the whole wait.
        TimeSpan? only = null;
        var single = new ManagedDirectorySystem((_, _, _, _) => new FakeLayer(), (_, _) => Kdc(KdcVerdict.KnowsTheAccount), _ => [],
            (_, _, _, timeout) => { only = timeout; throw new DirectoryException(LdapResultCodes.ConnectError, "closed"); });
        Assert.Throws<DirectoryException>(() => single.Run(new DirectoryTarget("dc9.lab.neon.test", 389, false, null, "lab.neon.test"), _ => 0));
        Assert.Equal(LdapConnection.ConnectTimeout, only);
    }

    /// <summary>For the domain's own name, the DC DNS gave is both the one connected to and the Kerberos name.</summary>
    [Fact]
    public async Task Run_ForTheDomainsName_SignsInAsTheDcDnsGave()
    {
        await using var server = FakeLdapServer.Start(async s =>
        {
            await s.ServeBindAsync(offer: [7, 0, 0x10, 0]);
        });

        string? host = null;
        string? opened = null;
        var system = new ManagedDirectorySystem((_, h, _, _) => { host = h; return new FakeLayer(); }, (_, _) => Kdc(KdcVerdict.KnowsTheAccount),
            _ => ["dc2.lab.neon.test", "dc1.lab.neon.test"],
            (h, _, _, _) =>
            {
                if (h == "dc2.lab.neon.test")
                {
                    throw new DirectoryException(LdapResultCodes.ConnectError, "down");
                }

                opened = h;
                return new LdapConnection(server.Connect());
            });

        system.Run(new DirectoryTarget("lab.neon.test", 389, false, null, "lab.neon.test"), _ => 0);

        Assert.Equal("dc1.lab.neon.test", opened);
        Assert.Equal("dc1.lab.neon.test", host);
    }

    /// <summary>
    /// A <c>runas</c> sign-in with no first ticket is what the DC's KDC says of the account (2026-10-20, the code review): a refused password only
    /// when it knows the account (clocks agreeing), or says it is locked or disabled; an unknown account, the clock, silence and the rest are worded apart.
    /// </summary>
    [Theory]
    [InlineData(KdcVerdict.KnowsTheAccount, LdapResultCodes.InvalidCredentials)]
    [InlineData(KdcVerdict.Revoked, LdapResultCodes.AccountRevoked)]   // its own code since 2026-10-23 (B8): never a password to hold
    [InlineData(KdcVerdict.UnknownAccount, LdapResultCodes.UnknownAccount)]
    [InlineData(KdcVerdict.ClockSkew, LdapResultCodes.ClockSkew)]
    [InlineData(KdcVerdict.Unreachable, LdapResultCodes.KdcUnreachable)]
    [InlineData(KdcVerdict.Other, LdapResultCodes.KerberosFailed)]
    public async Task ARunasSignInWithNoTicket_IsWhatTheKdcSays(KdcVerdict verdict, int expected)
    {
        await using var server = FakeLdapServer.Start(_ => Task.CompletedTask);
        var layer = new FakeLayer { FailAtStep = 1, FailCode = LdapResultCodes.TicketRefused };
        (string Address, string Principal)? probed = null;
        var system = new ManagedDirectorySystem((_, _, _, _) => layer, (a, p) => { probed = (a, p); return Kdc(verdict); }, _ => [], (_, _, _, _) => new LdapConnection(server.Connect()));

        var refused = Assert.Throws<DirectoryException>(() => system.Run(new DirectoryTarget("localhost", 389, false, new DirectoryLogin("reader@LAB.NEON.TEST", "x"), "lab.neon.test"), _ => 0));

        Assert.Equal(expected, refused.Code);
        Assert.Equal(("localhost", "reader@LAB.NEON.TEST"), probed);
        Assert.Equal(expected == LdapResultCodes.InvalidCredentials, DirectoryAccess.RefusedPassword(refused.Code, refused.Message));
    }

    /// <summary>A failure after the ticket (a later step, another status) never asks the KDC and is never a refused password.</summary>
    [Fact]
    public async Task ARunasSignInThatFailsLater_IsNeverTakenForARefusedPassword()
    {
        await using var server = FakeLdapServer.Start(async s =>
        {
            var first = await s.ReadAsync(wrapped: false);
            await s.SendAsync(Replies.Bind(first.Id, LdapResultCodes.SaslBindInProgress, creds: "s1"u8.ToArray()), wrapped: false);
        });

        bool probed = false;
        var system = new ManagedDirectorySystem((_, _, _, _) => new FakeLayer { FailAtStep = 2 }, (_, _) => { probed = true; return Kdc(KdcVerdict.KnowsTheAccount); }, _ => [],
            (_, _, _, _) => new LdapConnection(server.Connect()));

        var refused = Assert.Throws<DirectoryException>(() => system.Run(new DirectoryTarget("localhost", 389, false, new DirectoryLogin("reader@LAB.NEON.TEST", "x"), "lab.neon.test"), _ => 0));

        Assert.Equal(LdapResultCodes.KerberosFailed, refused.Code);
        Assert.False(probed);
    }

    /// <summary>The DC's own 0x31 to a GSSAPI bind is a ticket it would not take, not a password to hold.</summary>
    [Fact]
    public async Task TheServersInvalidCredentials_ToAGssapiBind_IsAKerberosFailure()
    {
        await using var server = FakeLdapServer.Start(async s =>
        {
            var bind = await s.ReadAsync(wrapped: false);
            await s.SendAsync(Replies.Bind(bind.Id, LdapResultCodes.InvalidCredentials, diagnostic: "80090308: LdapErr"), wrapped: false);
        });

        var system = new ManagedDirectorySystem((_, _, _, _) => new FakeLayer(), (_, _) => Kdc(KdcVerdict.KnowsTheAccount), _ => [], (_, _, _, _) => new LdapConnection(server.Connect()));

        var refused = Assert.Throws<DirectoryException>(() => system.Run(new DirectoryTarget("dc1.lab.neon.test", 389, false, new DirectoryLogin("reader@LAB.NEON.TEST", "x"), "lab.neon.test"), _ => 0));

        Assert.Equal(LdapResultCodes.KerberosFailed, refused.Code);
        Assert.False(DirectoryAccess.RefusedPassword(refused.Code, refused.Message));
    }

    [Fact]
    public async Task AWindowsSignInThatFails_IsNeverTakenForARefusedPassword()
    {
        await using var server = FakeLdapServer.Start(_ => Task.CompletedTask);
        bool probed = false;
        var system = new ManagedDirectorySystem((_, _, _, _) => new FakeLayer { FailAtStep = 1, FailCode = LdapResultCodes.TicketRefused }, (_, _) => { probed = true; return Kdc(KdcVerdict.KnowsTheAccount); }, _ => [],
            (_, _, _, _) => new LdapConnection(server.Connect()));

        var refused = Assert.Throws<DirectoryException>(() => system.Run(new DirectoryTarget("localhost", 389, false, null, "lab.neon.test"), _ => 0));

        Assert.Equal(LdapResultCodes.KerberosFailed, refused.Code);
        Assert.False(probed);
    }

    /// <summary>Only an explicit credential's first step answered <c>Unsupported</c> is a ticket refused (the AS exchange); the rest failed after it.</summary>
    [Theory]
    [InlineData(true, 1, NegotiateAuthenticationStatusCode.Unsupported, LdapResultCodes.TicketRefused)]
    [InlineData(false, 1, NegotiateAuthenticationStatusCode.Unsupported, LdapResultCodes.KerberosFailed)]
    [InlineData(true, 2, NegotiateAuthenticationStatusCode.Unsupported, LdapResultCodes.KerberosFailed)]
    [InlineData(true, 1, NegotiateAuthenticationStatusCode.GenericFailure, LdapResultCodes.KerberosFailed)]
    [InlineData(true, 1, NegotiateAuthenticationStatusCode.UnknownCredentials, LdapResultCodes.KerberosFailed)]
    [InlineData(true, 2, NegotiateAuthenticationStatusCode.MessageAltered, LdapResultCodes.KerberosFailed)]
    public void AFailedStep_IsATicketRefused_OnlyAtTheAsExchange(bool explicitCredential, int step, NegotiateAuthenticationStatusCode status, int expected) =>
        Assert.Equal(expected, NegotiateSaslLayer.FailureCode(explicitCredential, step, status));

    private static KdcAnswer Kdc(KdcVerdict verdict) => new(verdict, Skew: verdict == KdcVerdict.ClockSkew ? TimeSpan.FromMinutes(-12) : TimeSpan.Zero);

    [Theory]
    [InlineData(LdapResultCodes.SizeLimitExceeded, true, false)]
    [InlineData(LdapResultCodes.TimeLimitExceeded, true, true)]
    public async Task ALimitedSearch_IsTruncated_AndSaysWhichLimit(int code, bool truncated, bool timedOut)
    {
        await using var server = FakeLdapServer.Start(async s =>
        {
            await s.ServeBindAsync(offer: [7, 0, 0x10, 0]);
            var request = await s.ReadAsync(wrapped: true);
            await s.SendAsync(Replies.Entry(request.Id, "CN=a"), wrapped: true);
            await s.SendAsync(Replies.Done(request.Id, code), wrapped: true);
        });

        var connection = BoundOver(server);
        var results = SessionOver(connection).Search("DC=x", DirectoryScope.Subtree, "(cn=*)", ["cn"], 5, paged: false);

        Assert.Single(results.Entries);
        Assert.Equal(truncated, results.Truncated);
        Assert.Equal(timedOut, results.TimedOut);
    }

    [Fact]
    public async Task TheSizeLimit_EndsPaging_MarksItCut_AndAbandonsThePages()
    {
        (int Size, byte[] Cookie)? abandoned = null;
        await using var server = FakeLdapServer.Start(async s =>
        {
            await s.ServeBindAsync(offer: [7, 0, 0x10, 0]);
            var request = await s.ReadAsync(wrapped: true);
            for (int i = 0; i < 3; i++)
            {
                await s.SendAsync(Replies.Entry(request.Id, "CN=e" + i), wrapped: true);
            }

            await s.SendAsync(Replies.Done(request.Id, 0, cookie: [1, 7]), wrapped: true);

            // The abandon (2026-10-20, the code review: as wldap32's ldap_search_abandon_page): the same search, a page size of 0, the cookie.
            var abandon = await s.ReadAsync(wrapped: true);
            abandoned = abandon.Paged;
            await s.SendAsync(Replies.Done(abandon.Id, 0, cookie: []), wrapped: true);
            var next = await s.ReadAsync(wrapped: true);
            await s.SendAsync(Replies.Done(next.Id, 0), wrapped: true);
        });

        var session = SessionOver(BoundOver(server));
        var results = session.Search("DC=x", DirectoryScope.Subtree, "(cn=*)", ["cn"], 2, paged: true);
        var after = session.Search("DC=y", DirectoryScope.Base, "(cn=*)", ["cn"], 1, paged: false);

        Assert.Equal(2, results.Entries.Count);
        Assert.True(results.Truncated);
        Assert.NotNull(abandoned);
        Assert.Equal(0, abandoned.Value.Size);
        Assert.Equal([1, 7], abandoned.Value.Cookie);
        Assert.Empty(after.Entries);   // the connection is clean for the next search
    }

    /// <summary>An abandon the server never answers: the results read stand, and the connection is closed (best effort).</summary>
    [Fact]
    public async Task AnAbandonThatFails_KeepsTheResults_AndClosesTheConnection()
    {
        await using var server = FakeLdapServer.Start(async s =>
        {
            await s.ServeBindAsync(offer: [7, 0, 0x10, 0]);
            var request = await s.ReadAsync(wrapped: true);
            await s.SendAsync(Replies.Entry(request.Id, "CN=e0"), wrapped: true);
            await s.SendAsync(Replies.Done(request.Id, 0, cookie: [1]), wrapped: true);
            await s.ReadAsync(wrapped: true);
            s.Close();
        });

        var connection = BoundOver(server);
        var results = SessionOver(connection).Search("DC=x", DirectoryScope.Subtree, "(cn=*)", ["cn"], 1, paged: true);

        Assert.Single(results.Entries);
        Assert.True(results.Truncated);
        Assert.Throws<DirectoryException>(() => SessionOver(connection).Search("DC=y", DirectoryScope.Base, "(cn=*)", ["cn"], 1, paged: false));
    }

    [Theory]
    [InlineData("leaving", LdapResultCodes.ServerDown)]
    [InlineData("other-id", LdapResultCodes.DecodingError)]
    [InlineData("no-such-object", LdapResultCodes.NoSuchObject)]
    [InlineData("closed", LdapResultCodes.ServerDown)]
    public async Task AServerThatMisbehaves_IsWorded_NeverHangs(string how, int expected)
    {
        await using var server = FakeLdapServer.Start(async s =>
        {
            await s.ServeBindAsync(offer: [7, 0, 0x10, 0]);
            var request = await s.ReadAsync(wrapped: true);
            switch (how)
            {
                case "leaving":
                    await s.SendAsync(Replies.Notice(), wrapped: true);
                    break;
                case "other-id":
                    await s.SendAsync(Replies.Done(request.Id + 7, 0), wrapped: true);
                    break;
                case "no-such-object":
                    await s.SendAsync(Replies.Done(request.Id, LdapResultCodes.NoSuchObject, diagnostic: "0000208D"), wrapped: true);
                    break;
                default:
                    s.Close();
                    break;
            }
        });

        var refused = Assert.Throws<DirectoryException>(() => SessionOver(BoundOver(server)).Search("DC=x", DirectoryScope.Base, "(cn=*)", ["cn"], 1, paged: false));
        Assert.Equal(expected, refused.Code);
    }

    [Fact]
    public async Task ASlowServer_IsATimeout()
    {
        await using var server = FakeLdapServer.Start(async s =>
        {
            await s.ServeBindAsync(offer: [7, 0, 0x10, 0]);
            await s.ReadAsync(wrapped: true);
            await Task.Delay(TimeSpan.FromSeconds(10));
        });

        var refused = Assert.Throws<DirectoryException>(() => SessionOver(BoundOver(server)).Search("DC=x", DirectoryScope.Base, "(cn=*)", ["cn"], 1, paged: false, TimeSpan.FromMilliseconds(1)));
        Assert.Equal(LdapResultCodes.Timeout, refused.Code);
    }

    /// <summary>
    /// A server sending a byte now and then beats every read's timeout; the search's own deadline (its time limit and the margin, 6 s here) closes
    /// the connection under the read (2026-10-20, the code review).
    /// </summary>
    [Fact]
    public async Task ATricklingServer_IsATimeout_AtTheSearchsDeadline()
    {
        await using var server = FakeLdapServer.Start(async s =>
        {
            await s.ServeBindAsync(offer: [7, 0, 0x10, 0]);
            var request = await s.ReadAsync(wrapped: true);
            await s.TrickleAsync(Replies.Entry(request.Id, "CN=a", ("description", [new string('x', 400)])), TimeSpan.FromMilliseconds(100));
        });

        var connection = BoundOver(server);
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        var refused = Assert.Throws<DirectoryException>(() => SessionOver(connection).Search("DC=x", DirectoryScope.Base, "(cn=*)", ["cn"], 1, paged: false, TimeSpan.FromMilliseconds(1)));

        Assert.Equal(LdapResultCodes.Timeout, refused.Code);
        Assert.True(connection.Expired);
        Assert.InRange(System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalSeconds, 5, 20);
    }

    /// <summary>A deadline ends a read the stream itself would wait 15 s for, as a timeout, and the connection with it.</summary>
    [Fact]
    public async Task ADeadline_EndsABlockedRead_AsATimeout()
    {
        await using var server = FakeLdapServer.Start(async s =>
        {
            await s.ServeBindAsync(offer: [7, 0, 0x10, 0]);
            await Task.Delay(TimeSpan.FromSeconds(10));
        });

        var connection = BoundOver(server);
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        DirectoryException refused;
        using (connection.Within(TimeSpan.FromMilliseconds(300)))
        {
            refused = Assert.Throws<DirectoryException>(() => connection.Receive());
        }

        Assert.Equal(LdapResultCodes.Timeout, refused.Code);
        Assert.True(System.Diagnostics.Stopwatch.GetElapsedTime(started) < TimeSpan.FromSeconds(5));
        Assert.Equal(LdapResultCodes.Timeout, Assert.Throws<DirectoryException>(() => connection.Receive()).Code);
    }

    /// <summary>A server sending replies without end is cut off past what was asked for and the references allowed, its connection closed.</summary>
    [Fact]
    public async Task AFloodingServer_IsCutOff()
    {
        await using var server = FakeLdapServer.Start(async s =>
        {
            await s.ServeBindAsync(offer: [7, 0, 0x10, 0]);
            var request = await s.ReadAsync(wrapped: true);
            byte[] reference = Replies.Reference(request.Id);
            for (int i = 0; i < 3000; i++)
            {
                await s.SendAsync(reference, wrapped: true);
            }
        });

        var connection = BoundOver(server);
        var refused = Assert.Throws<DirectoryException>(() => SessionOver(connection).Search("DC=x", DirectoryScope.Subtree, "(cn=*)", ["cn"], 5, paged: false));

        Assert.Equal(LdapResultCodes.DecodingError, refused.Code);
        Assert.Throws<DirectoryException>(() => connection.Receive());
    }

    /// <summary>A bind answered for another request is a decoding error (2026-10-20, the code review).</summary>
    [Fact]
    public async Task ABindReply_ToAnotherRequest_IsRefused()
    {
        await using var server = FakeLdapServer.Start(async s =>
        {
            var bind = await s.ReadAsync(wrapped: false);
            await s.SendAsync(Replies.Bind(bind.Id + 1, LdapResultCodes.SaslBindInProgress, creds: "s1"u8.ToArray()), wrapped: false);
        });

        using var connection = new LdapConnection(server.Connect());
        var refused = Assert.Throws<DirectoryException>(() => SaslGssapiExchange.Bind(connection, new FakeLayer(), tls: false));
        Assert.Equal(LdapResultCodes.DecodingError, refused.Code);
    }

    /// <summary>The SASL reader's one buffer (2026-10-20, the code review): two messages in one wrapped buffer, then one split across three.</summary>
    [Fact]
    public async Task WrappedBuffers_HoldManyMessages_OrPartsOfOne()
    {
        await using var server = FakeLdapServer.Start(async s =>
        {
            await s.ServeBindAsync(offer: [7, 0, 0x10, 0]);
            byte[] first = Replies.Entry(5, "CN=one");
            byte[] second = Replies.Done(5, 0);
            await s.SendAsync([.. first, .. second], wrapped: true);
            byte[] big = Replies.Entry(6, "CN=big", ("description", [new string('y', 3000)]));
            await s.SendAsync(big[..7], wrapped: true);
            await s.SendAsync(big[7..2000], wrapped: true);
            await s.SendAsync([.. big[2000..], .. Replies.Done(6, 0)], wrapped: true);
        });

        var connection = BoundOver(server);
        Assert.Equal("CN=one", connection.Receive().Dn);
        Assert.Equal(LdapOp.SearchResultDone, connection.Receive().Op);
        var entry = connection.Receive();
        Assert.Equal("CN=big", entry.Dn);
        Assert.Equal(3000, entry.Attributes![0].Values[0].Length);
        Assert.Equal(6, connection.Receive().MessageId);
    }

    // ── Helpers ─────────────────────────────────────────────────────────────

    /// <summary>A bound, sealed connection to <paramref name="server"/>, whose script starts with <c>ServeBindAsync</c>.</summary>
    private static LdapConnection BoundOver(FakeLdapServer server)
    {
        var layer = new FakeLayer { Signed = true, Encrypted = true };
        var connection = new LdapConnection(server.Connect());
        var (security, maximum) = SaslGssapiExchange.Bind(connection, layer, tls: false);
        connection.StartSecurity(layer, security, maximum);
        return connection;
    }

    /// <summary>The system's own session over a connection already bound.</summary>
    private static IDirectorySession SessionOver(LdapConnection connection) => ManagedDirectorySystem.SessionOver(connection);

    /// <summary>A layer with no KDC: tokens <c>t1</c>, <c>t2</c>; wraps as <c>[0xFA, encrypted, …]</c>, the fake server's own format.</summary>
    private sealed class FakeLayer : ISaslLayer
    {
        public int Steps { get; private set; }

        public int FailAtStep { get; init; }

        public int FailCode { get; init; } = LdapResultCodes.KerberosFailed;

        public bool Signed { get; init; } = true;

        public bool Encrypted { get; init; } = true;

        public bool Disposed { get; private set; }

        public SaslStep Step(ReadOnlySpan<byte> incoming)
        {
            Steps++;
            if (Steps == FailAtStep)
            {
                throw new DirectoryException(FailCode, "the fake sign-in failed");
            }

            return Steps == 1 ? new SaslStep("t1"u8.ToArray(), false) : new SaslStep([], true);
        }

        public byte[] Wrap(ReadOnlySpan<byte> data, bool encrypt, out bool encrypted)
        {
            encrypted = encrypt;
            return [0xFA, (byte)(encrypt ? 1 : 0), .. data];
        }

        public byte[] Unwrap(ReadOnlySpan<byte> data, out bool wasEncrypted)
        {
            if (data.Length < 2 || data[0] != 0xFA)
            {
                throw new DirectoryException(LdapResultCodes.DecodingError, "not a fake buffer");
            }

            wasEncrypted = data[1] == 1;
            return data[2..].ToArray();
        }

        public void Dispose() => Disposed = true;
    }

    /// <summary>A request the fake server read: its id and op tag.</summary>
    private readonly record struct Request(int Id, int Op, byte[] Message)
    {
        /// <summary>A search's paged-results control: its size and cookie; null without one.</summary>
        public (int Size, byte[] Cookie)? Paged
        {
            get
            {
                var outer = new AsnReader(Message, AsnEncodingRules.BER).ReadSequence();
                outer.ReadInteger();
                outer.ReadEncodedValue();
                if (!outer.HasData)
                {
                    return null;
                }

                var control = outer.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 0, true)).ReadSequence();
                Assert.Equal(LdapMessages.PagedResultsOid, Encoding.UTF8.GetString(control.ReadOctetString()));
                var value = new AsnReader(control.ReadOctetString(), AsnEncodingRules.BER).ReadSequence();
                return ((int)value.ReadInteger(), value.ReadOctetString());
            }
        }
    }

    /// <summary>A loopback LDAP server running one script for one client.</summary>
    private sealed class FakeLdapServer : IAsyncDisposable
    {
        private readonly TcpListener _listener;
        private TcpClient? _client;
        private NetworkStream? _stream;

        // Set before the client is disposed (2026-11-12, the flake of 2026-10-22, seen again 2026-11-11): DisposeAsync on the test's thread
        // could dispose the client between the pool's accept and GetStream, which then threw ArgumentNullException. Only that window is
        // forgiven; a GetStream failure while not disposing still fails the test.
        private int _disposing;

        private FakeLdapServer()
        {
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
        }

        public Task Finished { get; private set; } = Task.CompletedTask;

        public List<bool> WrappedRequests { get; } = [];

        public static FakeLdapServer Start(Func<FakeLdapServer, Task> script)
        {
            var server = new FakeLdapServer();
            server.Finished = Task.Run(async () =>
            {
                server._client = await server._listener.AcceptTcpClientAsync();
                if (Volatile.Read(ref server._disposing) == 1)
                {
                    server._client.Dispose();   // accepted after DisposeAsync read a null client (2026-11-14, the review's #25): never left open
                    return;
                }

                try
                {
                    server._stream = server._client.GetStream();
                }
                catch (Exception) when (Volatile.Read(ref server._disposing) == 1)
                {
                    return;   // disposed between the accept and GetStream: the client's socket is already gone
                }
                try
                {
                    await script(server);
                }
                catch (IOException)
                {
                }
            });
            return server;
        }

        public Stream Connect()
        {
            var client = new TcpClient();
            client.Connect(IPAddress.Loopback, ((IPEndPoint)_listener.LocalEndpoint).Port);
            client.ReceiveTimeout = 15_000;
            return client.GetStream();
        }

        public void Close() => _client?.Close();

        public async Task<Request> ReadAsync(bool wrapped)
        {
            byte[] message;
            if (wrapped)
            {
                var head = new byte[4];
                await _stream!.ReadExactlyAsync(head);
                var token = new byte[System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(head)];
                await _stream.ReadExactlyAsync(token);
                Assert.Equal(0xFA, token[0]);
                WrappedRequests.Add(token[1] == 1);
                message = token[2..];
            }
            else
            {
                var head = new List<byte>();
                int? length = null;
                while (length is null)
                {
                    var one = new byte[1];
                    await _stream!.ReadExactlyAsync(one);
                    head.Add(one[0]);
                    length = LdapMessages.MessageLength(head.ToArray(), 1 << 20);
                }

                message = new byte[length.Value];
                head.CopyTo(message);
                await _stream!.ReadExactlyAsync(message.AsMemory(head.Count));
            }

            var outer = new AsnReader(message, AsnEncodingRules.BER).ReadSequence();
            int id = (int)outer.ReadInteger();
            return new Request(id, outer.PeekTag().TagValue, message);
        }

        public Task SendAsync(byte[] message, bool wrapped, bool encrypted = true) => _stream!.WriteAsync(wrapped ? Frame(message, encrypted) : message).AsTask();

        /// <summary>One wrapped buffer, a byte at a time every <paramref name="every"/>, until it is written or the client goes.</summary>
        public async Task TrickleAsync(byte[] message, TimeSpan every)
        {
            foreach (byte b in Frame(message, true))
            {
                await _stream!.WriteAsync(new[] { b });
                await Task.Delay(every);
            }
        }

        private static byte[] Frame(byte[] message, bool encrypted)
        {
            byte[] token = [0xFA, (byte)(encrypted ? 1 : 0), .. message];
            var head = new byte[4];
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(head, token.Length);
            return [.. head, .. token];
        }

        /// <summary>Two bind round trips, then the offer, then success; the reply is checked to be the fake's unencrypted wrap of 4+ bytes.</summary>
        public async Task ServeBindAsync(byte[] offer, bool glueRootDse = false)
        {
            var first = await ReadAsync(wrapped: false);
            await SendAsync(Replies.Bind(first.Id, LdapResultCodes.SaslBindInProgress, creds: "s1"u8.ToArray()), wrapped: false);
            var second = await ReadAsync(wrapped: false);
            await SendAsync(Replies.Bind(second.Id, LdapResultCodes.SaslBindInProgress, creds: [0xFA, 0, .. offer]), wrapped: false);
            var third = await ReadAsync(wrapped: false);
            byte[] ok = Replies.Bind(third.Id, LdapResultCodes.Success);
            await _stream!.WriteAsync(glueRootDse ? [.. ok, .. Frame(Replies.Entry(9, "", ("dnsHostName", ["DC1.lab.neon.test"])), true)] : ok);
        }

        public async Task ServeRootDseAsync(bool wrapped, string dnsHostName = "DC1.lab.neon.test")
        {
            var request = await ReadAsync(wrapped);
            await SendAsync(Replies.Entry(request.Id, "", ("dnsHostName", [dnsHostName]), ("defaultNamingContext", ["DC=lab,DC=neon,DC=test"])), wrapped);
            await SendAsync(Replies.Done(request.Id, 0), wrapped);
        }

        public async ValueTask DisposeAsync()
        {
            Volatile.Write(ref _disposing, 1);
            _client?.Dispose();
            _listener.Stop();
            try
            {
                await Finished.WaitAsync(TimeSpan.FromSeconds(5));
            }
            catch (Exception ex) when (ex is TimeoutException or SocketException or ObjectDisposedException or InvalidOperationException)   // the last: stopped before the accept began
            {
            }

            _client?.Dispose();   // the one the script ran on, and one accepted after the first dispose above
        }
    }

    /// <summary>Server replies, BER.</summary>
    private static class Replies
    {
        public static byte[] Bind(int id, int code, byte[]? creds = null, string diagnostic = "") => Result(id, 1, code, diagnostic, creds);

        public static byte[] Done(int id, int code, byte[]? cookie = null, string diagnostic = "")
        {
            var writer = new AsnWriter(AsnEncodingRules.BER);
            using (writer.PushSequence())
            {
                writer.WriteInteger(id);
                WriteResult(writer, 5, code, diagnostic, null);
                if (cookie is not null)
                {
                    using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0, true)))
                    using (writer.PushSequence())
                    {
                        writer.WriteOctetString(Encoding.UTF8.GetBytes(LdapMessages.PagedResultsOid));
                        var value = new AsnWriter(AsnEncodingRules.BER);
                        using (value.PushSequence())
                        {
                            value.WriteInteger(0);
                            value.WriteOctetString(cookie);
                        }

                        writer.WriteOctetString(value.Encode());
                    }
                }
            }

            return writer.Encode();
        }

        public static byte[] Notice() => Result(0, 24, LdapResultCodes.ServerDown + 0, "the server is shutting down", null);

        public static byte[] Reference(int id)
        {
            var writer = new AsnWriter(AsnEncodingRules.BER);
            using (writer.PushSequence())
            {
                writer.WriteInteger(id);
                using (writer.PushSequence(new Asn1Tag(TagClass.Application, 19, true)))
                {
                    writer.WriteOctetString("ldap://elsewhere/DC=x"u8);
                }
            }

            return writer.Encode();
        }

        public static byte[] Entry(int id, string dn, params (string Name, string[] Values)[] attributes)
        {
            var writer = new AsnWriter(AsnEncodingRules.BER);
            using (writer.PushSequence())
            {
                writer.WriteInteger(id);
                using (writer.PushSequence(new Asn1Tag(TagClass.Application, 4, true)))
                {
                    writer.WriteOctetString(Encoding.UTF8.GetBytes(dn));
                    using (writer.PushSequence())
                    {
                        foreach (var (name, values) in attributes)
                        {
                            using (writer.PushSequence())
                            {
                                writer.WriteOctetString(Encoding.UTF8.GetBytes(name));
                                using (writer.PushSetOf())
                                {
                                    foreach (string value in values)
                                    {
                                        writer.WriteOctetString(Encoding.UTF8.GetBytes(value));
                                    }
                                }
                            }
                        }
                    }
                }
            }

            return writer.Encode();
        }

        private static byte[] Result(int id, int op, int code, string diagnostic, byte[]? creds)
        {
            var writer = new AsnWriter(AsnEncodingRules.BER);
            using (writer.PushSequence())
            {
                writer.WriteInteger(id);
                WriteResult(writer, op, code, diagnostic, creds);
            }

            return writer.Encode();
        }

        private static void WriteResult(AsnWriter writer, int op, int code, string diagnostic, byte[]? creds)
        {
            using (writer.PushSequence(new Asn1Tag(TagClass.Application, op, true)))
            {
                var enumerated = new AsnWriter(AsnEncodingRules.BER);
                enumerated.WriteInteger(code);
                byte[] bytes = enumerated.Encode();
                bytes[0] = 0x0A;
                writer.WriteEncodedValue(bytes);
                writer.WriteOctetString([]);
                writer.WriteOctetString(Encoding.UTF8.GetBytes(diagnostic));
                if (creds is not null)
                {
                    writer.WriteOctetString(creds, new Asn1Tag(TagClass.ContextSpecific, 7));
                }
            }
        }
    }
}
