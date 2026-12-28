using System.Diagnostics;
using System.Text.Json;
using NeonSidekick.Llm.Tools;
using NeonSidekick.Plans;
using NeonSidekick.ProjectInit;
using Xunit;

namespace NeonSidekick.Tests;

/// <summary>
/// The secret rules every tool shares, as the last-10 review found them wanting (2026-12-28, its #2, #3, #9-#12, #14-#17, #19-#24): each text it
/// reported, their harmless neighbors, and long bodies of near misses. Every secret below holds the word SECRET.
/// </summary>
public class ToolRedactionTests
{
    private const string KeyLine = "MIIEvSECRETabcdefghijklmnop";

    [Theory]
    // #2, #11: the commands' own order
    [InlineData(@"net use Z: \\srv\share SECRETpw /user:dom\bob")]
    [InlineData(@"net use Z: ""\\srv\my share"" SECRETpw /user:dom\bob")]
    [InlineData(@"net use Z: \\srv\share /user:dom\bob SECRETpw")]
    [InlineData("net user /add bob SECRETpw")]
    [InlineData("net user bob /add SECRETpw")]
    [InlineData("net user bob SECRETpw /add")]
    [InlineData("ConvertTo-SecureString -AsPlainText \"SECRETpw\" -Force")]
    [InlineData("ConvertTo-SecureString -AsPlainText -Force -String \"SECRETpw\"")]
    [InlineData("\"SECRETpw\" | ConvertTo-SecureString -AsPlainText -Force")]
    [InlineData("'SECRETpw' | ConvertTo-SecureString -AsPlainText -Force")]
    // #3: longer names, a diff's marks
    [InlineData("DB_PASSWORD=SECRETpw")]
    [InlineData("MYSQL_ROOT_PASSWORD=SECRETpw")]
    [InlineData("GITHUB_TOKEN=SECRETkey")]
    [InlineData("GITHUB_TOKEN: SECRETkey")]
    [InlineData("X-Api-Key: SECRETkey")]
    [InlineData("DB_PASS=SECRETpw")]
    [InlineData("PGPASSWORD=SECRETpw psql")]
    [InlineData("-DB_PASSWORD=SECRETpw\n+port=1")]
    [InlineData("a\n+DB_PASSWORD=SECRETpw")]
    [InlineData("-password: SECRETpw")]
    // #9, #19: a value to its own quote
    [InlineData("{password:\"ab\\\"cdSECRET\"}")]
    [InlineData("password: 'it\\'sSECRET'")]
    [InlineData("password=\"SECRETpw\\\"")]
    [InlineData("$password = \"ab\\\"SECRET\"")]
    [InlineData("password = N'SECRETpw'")]
    [InlineData("PASSWORD = 'it''sSECRET'")]
    [InlineData("CREATE USER bob IDENTIFIED BY 'SECRETpw'")]
    [InlineData("CREATE USER bob IDENTIFIED BY \"SECRETpw\"")]
    [InlineData("CREATE USER bob IDENTIFIED WITH mysql_native_password BY 'SECRETpw'")]
    [InlineData("ALTER USER bob IDENTIFIED BY SECRETpw;")]
    [InlineData("ALTER USER bob PASSWORD 'SECRETpw'")]
    [InlineData("SET PASSWORD = PASSWORD('SECRETpw')")]
    // #10, #15: headers
    [InlineData("{headers:{Authorization:\"Bearer abcSECRET123\"}}")]
    [InlineData("headers['Authorization'] = 'Bearer abcSECRET123'")]
    [InlineData("curl -H \"Authorization: token abcSECRET123\"")]
    [InlineData("Authorization: SECRET0123456789abcdef")]
    [InlineData("Cookie: sid=SECRETcookie; theme=dark")]
    [InlineData("Set-Cookie: JSESSIONID=SECRETid; Path=/")]
    [InlineData("curl -H 'Cookie: sid=SECRETcookie; b=2' https://x")]
    // #12, #17, #23: tags
    [InlineData("<add key=\"ApiKey\" value=\"SECRETkey\" />")]
    [InlineData("<add key=\"DbPassword\" value=\"SECRETkey\" />")]
    [InlineData("<password type=\"x\">SECRETpw</password>")]
    [InlineData("<wsse:Password>SECRETpw</wsse:Password>")]
    [InlineData("<password><![CDATA[SECRETpw]]></password>")]
    [InlineData("passphrase: SECRETpw")]
    // #14: other programs' switches
    [InlineData("curl -u bob:SECRETpw https://host")]
    [InlineData("curl https://get.curl.se -u bob:SECRETpw")]
    [InlineData("sqlcmd -i bcp.sql -PSECRETpw")]
    [InlineData("curl --user \"bob:my SECRETpw\" https://host")]
    [InlineData("plink.exe -ssh bob@host -pw SECRETpw")]
    [InlineData("signtool sign /f cert.pfx /p SECRETpw app.exe")]
    [InlineData("app.exe --db-password SECRETpw")]
    [InlineData("wget --http-password=SECRETpw")]
    [InlineData("sqlcmd -S host -U sa -PSECRETpw")]
    [InlineData("sqlcmd -S host -U sa -P SECRETpw")]
    [InlineData("bcp db.t out f -U sa -PSECRETpw")]
    [InlineData("keytool -storepass SECRETpw")]
    [InlineData("java -Djavax.net.ssl.keyStorePassword=SECRETpw")]
    // #16, #20: addresses, and keys known by their shape
    [InlineData("mongodb://bob:abc@SECRETpw@host/db")]
    [InlineData("https://bob:abc/SECRETpw@host/db")]
    [InlineData("https://ghp_SECRETabcdefghijklmnopqrstuv@github.com/a/b.git")]
    [InlineData("it said ghp_SECRETabcdefghijklmnopqrstuv there")]
    [InlineData("key sk-SECRETabcdefghijklmnopqrstuv")]
    [InlineData("key sk-proj-SECRET4-abcdefghijklmnop")]
    // #21, #22: lists and variables
    [InlineData("\"args\": [\"--api-key\", \"SECRETkey\"]")]
    [InlineData("command: [\"redis-server\",\"--password\",\"SECRETpw\"]")]
    [InlineData("['--password', 'SECRETpw']")]
    [InlineData("$pass = \"SECRETpw\"")]
    [InlineData("$dbPass = 'SECRETpw'")]
    [InlineData("$env:DB_PASS = \"SECRETpw\"")]
    [InlineData("$accessKey = \"SECRETkey\"")]
    // #24: a key cut in two
    [InlineData("-----BEGIN RSA PRIVATE KEY-----\n" + KeyLine + "\n" + KeyLine)]
    [InlineData("-----BEGIN RSA PRIVATE KEY-----\nProc-Type: 4,ENCRYPTED\n\n" + KeyLine)]
    [InlineData("+-----BEGIN PRIVATE KEY-----\r\n+" + KeyLine)]
    [InlineData(KeyLine + "\n" + KeyLine + "\nSECRET==\n-----END PRIVATE KEY-----")]
    [InlineData("-" + KeyLine + "\r\n-" + KeyLine + "\r\n------END PRIVATE KEY-----")]
    [InlineData("    " + KeyLine + "\n    " + KeyLine + "\n    -----END PRIVATE KEY-----")]
    // The review of the fixes: a value ending in a backslash, curl's joined flags, a query's own ; and names that end like a tokenizer's.
    [InlineData("Server=x;Password=\"SECRETa\\\";User=bob;Pwd=\"SECRETb\"")]
    [InlineData("$password = \"SECRETa\\\"; $token = \"SECRETb\"")]
    [InlineData("--password \"SECRETa\\\" --token \"SECRETb\"")]
    [InlineData("password='SECRETa\\' token='SECRETb'")]
    [InlineData("Password=\"SECRETa\\\";Port=1;Pwd=SECRETb")]
    [InlineData("password = \"abc\\\"SECRETb\"")]
    [InlineData("curl -su bob:SECRETpw https://x")]
    [InlineData("curl -sSLu bob:SECRETpw https://x")]
    [InlineData("curl -sku admin:SECRETpw https://nas/api")]
    [InlineData("sqlcmd -S srv -Q \"select 1; go\" -U sa -P SECRETpw")]
    [InlineData("admin_token: SECRETkey")]
    [InlineData("frontend_token: SECRETkey")]
    public void EveryReportedSecret_IsHidden_Everywhere(string text)
    {
        foreach (string shown in new[] { ToolRedaction.Text(text), ToolRedaction.Prose(text), ToolRedaction.Data(text) })
        {
            Assert.DoesNotContain("SECRET", shown, StringComparison.Ordinal);
            Assert.Contains(ToolRedaction.Placeholder, shown, StringComparison.Ordinal);
        }
    }

    /// <summary>The same in JSON's strings, as a page's data and a tool's arguments hold them: what is left is still JSON.</summary>
    [Theory]
    [InlineData("DB_PASSWORD=SECRETpw\nport=1")]
    [InlineData("line\nGITHUB_TOKEN: SECRETkey\nend")]
    [InlineData("-DB_PASSWORD=SECRETpw")]
    [InlineData("a\n-DB_PASSWORD=SECRETpw\n+x")]
    [InlineData("DB_PASSWORD: \"a SECRETpw\"")]
    [InlineData("tool --db-password \"SECRETpw\"")]
    [InlineData("[\"--password\", \"SECRETpw\"]")]
    [InlineData("{\"password\":\"SECRETpw\",\"x\":1}")]
    [InlineData("curl -H \"Authorization: token abcSECRET123\"\nnext")]
    [InlineData("curl -u \"bob:SECRETpw\" https://x")]
    [InlineData("Cookie: sid=SECRETid\nHost: x")]
    [InlineData("sqlcmd -S . -P \"SECRETpw\"")]
    [InlineData("CREATE USER a IDENTIFIED BY \"SECRETpw\"")]
    [InlineData("\"SECRETpw\" | ConvertTo-SecureString -AsPlainText -Force")]
    [InlineData("<add key=\"DbPassword\" value=\"SECRETpw\" />")]
    [InlineData("net use Z: \"\\\\srv\\share\" \"SECRETpw\" /user:bob")]
    [InlineData(KeyLine + "\n" + KeyLine + "\n-----END PRIVATE KEY-----\nafter")]
    [InlineData("-----BEGIN PRIVATE KEY-----\n" + KeyLine + "\n" + KeyLine)]
    public void InAString_TheSecretGoes_AndTheJsonStays(string text)
    {
        string plain = "{\"log\":\"" + JsonEncodedText.Encode(text, System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping) + "\",\"n\":1}";
        foreach (string json in new[] { plain, "{\"log\":" + "\"" + JsonEncodedText.Encode(text) + "\"" + ",\"n\":1}" })
        {
            string shown = ToolRedaction.Data(json);
            Assert.DoesNotContain("SECRET", shown, StringComparison.Ordinal);
            using var read = JsonDocument.Parse(shown);
            Assert.Equal(1, read.RootElement.GetProperty("n").GetInt32());
        }
    }

    [Theory]
    [InlineData("passwordLastSet: 2026-10-01")]
    [InlineData("pwdLastSet=0")]
    [InlineData("token_type=bearer")]
    [InlineData("--token-type id")]
    [InlineData("max_tokens=5")]
    [InlineData("next_page_token=abc")]
    [InlineData("next_page_token: abc")]
    [InlineData("list --page-token abc")]
    [InlineData("Elevated Token: Yes")]
    [InlineData("the token for the tunnel is renewed hourly")]
    [InlineData("$passed = \"1\"")]
    [InlineData("$passCount = \"3\"")]
    [InlineData("$compass = \"n\"")]
    [InlineData("$bypass = \"n\"")]
    [InlineData("first-pass: 3")]
    [InlineData("mvn -Prelease")]
    [InlineData("psql --no-password mydb")]
    [InlineData("[\"--no-password\", \"db\"]")]
    [InlineData("docker run -u 1000:1000 img")]
    [InlineData("msbuild /property:Configuration=Release")]
    [InlineData("signtool verify /pa x.exe")]
    [InlineData("sqlcmd -S . -E -Q \"select 1\"")]
    [InlineData("patterns identified by the reviewer")]
    [InlineData("a === 'password' || b === 'x'")]
    [InlineData("the password (see below) is set")]
    [InlineData("net user bob /delete; Get-Date")]
    [InlineData("net user alice\nnext line")]
    [InlineData("net use Z: /delete")]
    [InlineData("Authorization: required for every request")]
    [InlineData("Cookie: a small text file")]
    [InlineData("git@github.com:a/b")]
    [InlineData("https://host/@user/post")]
    [InlineData("http://localhost:3000/@vite/client")]
    [InlineData("http://[::1]:3000/@vite")]
    [InlineData("class sk-spinner-fading-circle-container")]
    [InlineData("<add key=\"Theme\" value=\"dark\" />")]
    [InlineData("the file ends at -----END PRIVATE KEY-----")]
    [InlineData("eos_token: \"<|im_end|>\"")]
    [InlineData("{\"pad_token\": \"<pad>\"}")]
    [InlineData("max_token: 4096")]
    [InlineData("cost_per_token: 0.002")]
    [InlineData("http://localhost:${PORT}/@vite/client")]
    [InlineData("http://localhost:${port}/node_modules/foo@1.2.3/index.js")]
    [InlineData("http://localhost:{port}/a@b")]
    [InlineData("http://localhost:$PORT/@vite/client")]
    [InlineData("file://C:/node_modules/foo@1.2.3/index.js")]
    [InlineData("sqlcmd -S srv -E -Q \"select 1\" | Select-Object -Property Name")]
    [InlineData("sqlcmd -S srv -E -i a.sql; Get-Content -Path C:\\logs\\out.txt")]
    [InlineData("net user /domain | findstr bob")]
    [InlineData("net user bob 2>&1 | findstr x")]
    [InlineData("curl -s https://x | docker run -u 1000:1000 img")]
    public void TheirHarmlessNeighbors_Stay(string text)
    {
        Assert.Equal(text, ToolRedaction.Text(text));
        Assert.Equal(text, ToolRedaction.Prose(text));
        Assert.Equal(text, ToolRedaction.Data(text));
    }

    /// <summary>The short switches are <see cref="ToolRedaction.Text"/>'s alone, by design.</summary>
    [Theory]
    [InlineData("docker run -p 80:80 img")]
    [InlineData("mkdir -p out")]
    public void AShortSwitch_StaysInProseAndData(string text)
    {
        Assert.Equal(text, ToolRedaction.Prose(text));
        Assert.Equal(text, ToolRedaction.Data(text));
    }

    [Fact]
    public void WhatStandsAroundASecret_Stays()
    {
        Assert.Equal("AWS_SECRET_ACCESS_KEY=<redacted>", ToolRedaction.Text("AWS_SECRET_ACCESS_KEY=x1"));
        Assert.Equal("AWS_SECRET_ACCESS_KEY=<redacted>", ToolRedaction.Data("AWS_SECRET_ACCESS_KEY=x1"));
        Assert.Equal("-DB_PASSWORD=<redacted>\n+port=1", ToolRedaction.Text("-DB_PASSWORD=x1\n+port=1"));
        Assert.Equal("https://bob:<redacted>@host/db", ToolRedaction.Text("https://bob:a@b@host/db"));
        Assert.Equal("{\"u\":\"mongodb://bob:<redacted>@host\",\"mail\":\"x@y.z\"}", ToolRedaction.Data("{\"u\":\"mongodb://bob:pw@host\",\"mail\":\"x@y.z\"}"));
        Assert.Equal("[\"--password\", \"<redacted>\", \"-v\"]", ToolRedaction.Text("[\"--password\", \"x1\", \"-v\"]"));
        Assert.Equal("<add key=\"ApiKey\" value=\"<redacted>\" />", ToolRedaction.Text("<add key=\"ApiKey\" value=\"x1\" />"));
        Assert.Equal("<redacted>\nplain text stays", ToolRedaction.Text("-----BEGIN PRIVATE KEY-----\n" + KeyLine + "\nplain text stays"));
        Assert.Equal("above it\n<redacted>\n-----END PRIVATE KEY-----\nbelow", ToolRedaction.Text("above it\n" + KeyLine + "\n" + KeyLine + "\nab==\n-----END PRIVATE KEY-----\nbelow"));
    }

    /// <summary>#24: the lines a check's tail drops held the key's BEGIN.</summary>
    [Fact]
    public void AChecksTail_IsRedactedBeforeItIsCut()
    {
        string tail = "-----BEGIN PRIVATE KEY-----\n" + string.Join('\n', Enumerable.Repeat(KeyLine, RalphLog.TailLines + 5)) + "\ndone";
        Assert.DoesNotContain("SECRET", RalphLog.CleanTail(tail), StringComparison.Ordinal);
        Assert.EndsWith("done", RalphLog.CleanTail(tail), StringComparison.Ordinal);
    }

    [Fact]
    public void ProjectNotes_UseTheSameRules() =>
        Assert.Equal("aws <redacted> here", ProjectSecrets.Mask("aws AKIAABCDEFGHIJKLMNOP here"));

    /// <summary>Two million characters of near misses, each read in a moment: a rule that reads on from every place takes minutes.</summary>
    [Theory]
    [InlineData("a")]
    [InlineData("a_")]
    [InlineData("\\n-")]
    [InlineData("\"-")]
    [InlineData("\\u003d")]
    [InlineData("a_\\u0027")]
    [InlineData("token\\\"")]
    [InlineData("sk-abc-")]
    [InlineData("x://a:")]
    [InlineData("x://a:b@")]
    [InlineData("-----BEGIN PRIVATE KEY-----\n")]
    [InlineData("-----END PRIVATE KEY-----\n")]
    [InlineData("MIIEvAIBADANBgkqhkiG9w0BAQEFAASC\n")]
    [InlineData("Authorization:")]
    [InlineData("Cookie: a")]
    [InlineData("net use \\\\a a ")]
    [InlineData("net user a ")]
    [InlineData("sqlcmd ")]
    [InlineData("curl -u ")]
    [InlineData("signtool /p")]
    [InlineData("password=\"\\\"")]
    [InlineData("password '")]
    [InlineData("$password")]
    [InlineData("\"--password\",")]
    [InlineData("<password a>")]
    [InlineData("key=\"")]
    [InlineData("password=\"a\\\"; -a-a-a-a")]
    [InlineData("password=\"\\\";")]
    [InlineData("curl \"a\" -s ")]
    [InlineData("sqlcmd 'a")]
    public void ALongBodyOfNearMisses_IsQuick(string piece)
    {
        string body = string.Concat(Enumerable.Repeat(piece, 2_000_000 / piece.Length));
        ToolRedaction.Text(piece);
        ToolRedaction.Data(piece);
        var watch = Stopwatch.StartNew();
        ToolRedaction.Text(body);
        var text = watch.Elapsed;
        ToolRedaction.Data(body);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(30), $"Text {text.TotalSeconds:0.0} s, both {watch.Elapsed.TotalSeconds:0.0} s");
    }
}
