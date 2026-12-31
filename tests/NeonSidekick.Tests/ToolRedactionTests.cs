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
    // The last-15 review (2026-12-30), #2, #31: names run together, more names, endings
    [InlineData("\"DbPassword\": \"SECRETpw1\"")]
    [InlineData("adminPassword=SECRETpw1")]
    [InlineData("Smtp__Password=SECRETpw1")]
    [InlineData("githubToken = \"SECRETkey1\"")]
    [InlineData("\"AwsSecretAccessKey\": \"SECRETkey1\"")]
    [InlineData("smtpPass=SECRETpw1")]
    [InlineData("tool --adminPassword SECRETpw1")]
    [InlineData("ENCRYPTION_KEY=SECRETkey1")]
    [InlineData("JWT_SIGNING_KEY=SECRETkey1")]
    [InlineData("STRIPE_SIGNING_KEY=SECRETkey1")]
    [InlineData("tool --secret-key SECRETkey1")]
    [InlineData("db_pass=SECRETpw1")]
    [InlineData("password2=SECRETpw1")]
    [InlineData("DB_PASSWORD_PROD=SECRETpw1")]
    [InlineData("//registry.npmjs.org/:_authToken=SECRETkey1")]
    [InlineData("token: \"SECRETkey1\"")]
    [InlineData("{\"token\": \"SECRETkey1\"}")]
    [InlineData("{\"auth\": \"SECRETkey1\"}")]
    // #31: the ways a name and its value stand side by side
    [InlineData("'password' => 'SECRETpw1',")]
    [InlineData("password := \"SECRETpw1\"")]
    [InlineData("password: str = \"SECRETpw1\"")]
    [InlineData("const password: string = 'SECRETpw1';")]
    [InlineData("public string Password { get; set; } = \"SECRETpw1\";")]
    [InlineData("config[\"Password\"] = \"SECRETpw1\";")]
    [InlineData("os.environ[\"DB_PASSWORD\"] = \"SECRETpw1\"")]
    [InlineData("**Password:** SECRETpw1")]
    [InlineData("**Password**: SECRETpw1")]
    [InlineData("| Password | SECRETpw1 |")]
    [InlineData("`password`: `SECRETpw1`")]
    [InlineData("password: |\n  SECRETpw1\n  SECRETpw2\nport: 1")]
    [InlineData("password: [\"SECRETpw1\"]")]
    [InlineData("ENV DB_PASSWORD SECRET pw1")]
    [InlineData("setx DB_PASSWORD SECRETpw1")]
    [InlineData("set \"DB_PASSWORD=a SECRETpw1\"")]
    [InlineData("[Environment]::SetEnvironmentVariable(\"DB_PASSWORD\", \"SECRETpw1\")")]
    [InlineData("- name: DB_PASSWORD\n  value: SECRETpw1")]
    [InlineData("{\"name\":\"DB_PASSWORD\",\"value\":\"SECRETpw1\"}")]
    [InlineData("<property name=\"password\">SECRETpw1</property>")]
    [InlineData("<key>Password</key>\n<string>SECRETpw1</string>")]
    // #26: a bare value to its line's end, where its name starts the line
    [InlineData("DB_PASSWORD=Tr&SECRET,9x")]
    [InlineData("+DB_PASSWORD=Tr,SECRET;9x\n+port=1")]
    [InlineData("export DB_PASSWORD=it's SECRET")]
    [InlineData("a: 1\n  password: correct horse SECRET")]
    // #30: quotes a string escapes, in every rule
    [InlineData("{\"body\":\"{\\\"password\\\":\\\"SECRETpw1\\\"}\"}")]
    [InlineData("{\"body\":\"{\\u0022password\\u0022:\\u0022SECRETpw1\\u0022}\"}")]
    [InlineData("{\"cmd\":\"mysql --password=\\\"SECRETpw1\\\" -u x\"}")]
    [InlineData("{\"cmd\":\"app --password \\\"SECRETpw1\\\"\"}")]
    [InlineData("{\"cs\":\"Server=x;Password=\\\"SECRETpw1\\\"\"}")]
    [InlineData("{\"cs\":\"Server=x;Password=\\u0027SECRETpw1\\u0027\"}")]
    [InlineData("{\"cmd\":\"$password = \\\"SECRETpw1\\\"\"}")]
    [InlineData("{\"cmd\":\"ConvertTo-SecureString \\\"SECRETpw1\\\" -AsPlainText\"}")]
    [InlineData("{\"cmd\":\"net user bob \\\"SECRETpw1\\\"\"}")]
    [InlineData("{\"sql\":\"ALTER USER bob IDENTIFIED BY \\\"SECRETpw1\\\"\"}")]
    [InlineData("{\"cmd\":\"mysql -p\\\"SECRETpw1\\\" shop\"}")]
    // #29, #32: headers
    [InlineData("Set-Cookie: sid=\"SECRETid\"; Path=/")]
    [InlineData("Cookie: prefs=\"a\"; sid=SECRETid")]
    [InlineData("curl -H 'Cookie: prefs=\"a\"; sid=SECRETid' https://x")]
    [InlineData("headers.set('Authorization', 'Bearer SECRET1')")]
    [InlineData("client.DefaultRequestHeaders.Add(\"Authorization\", \"Bearer SECRET1\");")]
    [InlineData("client.DefaultRequestHeaders.Add(\"X-Api-Key\", \"SECRET1\");")]
    [InlineData("new AuthenticationHeaderValue(\"Bearer\", \"SECRET1\")")]
    [InlineData("map[Authorization:[Bearer SECRET1] Accept:[*/*]]")]
    [InlineData("{\"Authorization\": [\"Bearer SECRET1\"]}")]
    [InlineData("Authorization: Token token=\"SECRET1\"")]
    [InlineData("Authorization: Digest username=\"bob\", realm=\"x\", response=\"SECRET1\"")]
    [InlineData("curl -H 'Authorization: OAuth oauth_token=\"SECRET1\", oauth_signature=\"SECRET2\"' https://x")]
    [InlineData("Authorization: Bearer \"SECRET1\"")]
    // #28: commands wrapped over lines, a password alone in quotes, lists
    [InlineData("curl -X POST https://host/x \\\n  -u bob:SECRETpw")]
    [InlineData("curl -d '{\n  \"a\": 1\n}' -u bob:SECRETpw https://x")]
    [InlineData("curl -u bob:'SECRETpw!' https://x")]
    [InlineData("curl -u bob:\"SECRET pw\" https://x")]
    [InlineData("[\"CMD\", \"curl\", \"-u\", \"elastic:SECRETpw\", \"http://x\"]")]
    [InlineData("sqlcmd -S host `\n  -P SECRETpw")]
    [InlineData("signtool sign /f c.pfx ^\n  /p SECRETpw a.exe")]
    // #33: more commands
    [InlineData("mysql -u root -p'SECRETpw1' db")]
    [InlineData("mysql -u root -p\"SECRETpw1\" db")]
    [InlineData("mysqldump -pSECRETpw1 shop")]
    [InlineData("[\"mysql\",\"-p\",\"SECRETpw1\"]")]
    [InlineData("sshpass -p SECRETpw1 ssh host")]
    [InlineData("docker login -u bob -p SECRETpw1 ghcr.io")]
    [InlineData("redis-cli -a SECRETpw1 ping")]
    [InlineData("sqlplus bob/SECRETpw1@db")]
    [InlineData("jdbc:oracle:thin:bob/SECRETpw1@//h:1521/x")]
    [InlineData("new NetworkCredential(\"bob\", \"SECRETpw1\")")]
    [InlineData("[pscredential]::new('bob', 'SECRETpw1')")]
    [InlineData("New-Object PSCredential -ArgumentList 'bob', 'SECRETpw1'")]
    [InlineData("curl --oauth2-bearer SECRETkey1 https://x")]
    [InlineData("java -Dtoken=SECRETkey1 -jar a.jar")]
    [InlineData("htpasswd -b f bob SECRETpw1")]
    [InlineData("htpasswd -nb bob SECRETpw1")]
    [InlineData("echo \"bob:SECRETpw1\" | chpasswd")]
    // #33: SQL
    [InlineData("SET PASSWORD FOR bob = 'SECRETpw1'")]
    [InlineData("CREATE ROLE r IDENTIFIED BY SECRETpw1")]
    [InlineData("CREATE DATABASE LINK l CONNECT TO bob IDENTIFIED BY SECRETpw1 USING 'x'")]
    [InlineData("ALTER USER bob IDENTIFIED BY \"SECRETpw1\" REPLACE \"SECRETpw2\"")]
    [InlineData("CREATE USER bob IDENTIFIED WITH mysql_native_password AS 'SECRETpw1'")]
    [InlineData("UPDATE users SET password = MD5('SECRETpw1')")]
    [InlineData("UPDATE users SET [Password] = N'SECRETpw1'")]
    [InlineData("SELECT 1 FROM users WHERE password LIKE 'SECRETpw1'")]
    [InlineData("SELECT 1 FROM users WHERE password IN ('SECRETpw1')")]
    // #9, #33: keys known by their shape
    [InlineData("login(\"hf_SECRETabcdefghijklmnopqrstuvwxyz\")")]
    [InlineData("key AIzaSECRETabcdefghijklmnopqrstuvwxyz012")]
    [InlineData("glpat-SECRETabcdefghijklm")]
    [InlineData("npm_SECRETabcdefghijklmnopqrstuvwxyz01")]
    [InlineData("sk_live_SECRETabcdefghijkl")]
    [InlineData("xapp-1-A0123-SECRETabc")]
    [InlineData("https:\\/\\/bob:SECRETpw@h\\/x")]
    [InlineData("-----BEGIN PGP PRIVATE KEY BLOCK-----\nVersion: x\n\nSECRETabcdefghijklmnop\n=SECR")]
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
    [InlineData("Set-Cookie: sid=\"SECRETid\"; Path=/\nnext")]
    [InlineData("line\nCookie: prefs=\"a\"; sid=SECRETid")]
    [InlineData("Authorization: Digest realm=\"x\", response=\"SECRET1\"\nnext")]
    [InlineData("headers.Add(\"Authorization\", \"Bearer SECRET1\");")]
    [InlineData("headers.Add(\"X-Api-Key\", \"SECRET1\");")]
    [InlineData("config[\"Password\"] = \"SECRETpw\";")]
    [InlineData("new NetworkCredential(\"bob\", \"SECRETpw\")")]
    [InlineData("mysql -p\"SECRETpw\" shop")]
    [InlineData("curl -u bob:\"SECRETpw\" https://x")]
    [InlineData("[\"curl\",\"-u\",\"bob:SECRETpw\"]")]
    [InlineData("SET PASSWORD FOR bob = \"SECRETpw\"")]
    [InlineData("<property name=\"password\">SECRETpw</property>")]
    public void InAString_TheSecretGoes_AndTheJsonStays(string text)
    {
        string plain = "{\"log\":\"" + JsonEncodedText.Encode(text, System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping) + "\",\"n\":1}";
        foreach (string json in new[] { plain, "{\"log\":" + "\"" + JsonEncodedText.Encode(text) + "\"" + ",\"n\":1}" })
        {
            // Text and Prose too since 2026-12-30 (the last-15 review's #30): a log keeps a tool's arguments as JSON.
            foreach (string shown in new[] { ToolRedaction.Data(json), ToolRedaction.Text(json), ToolRedaction.Prose(json) })
            {
                Assert.DoesNotContain("SECRET", shown, StringComparison.Ordinal);
                using var read = JsonDocument.Parse(shown);
                Assert.Equal(1, read.RootElement.GetProperty("n").GetInt32());
            }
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
    // The last-15 review (2026-12-30), #34 and the new names' own neighbors
    [InlineData("DB_PASSWORD=\nDB_HOST=localhost\nDB_PORT=5432")]
    [InlineData("+DB_PASSWORD=\n+DB_HOST=localhost")]
    [InlineData("password:\n  type: string")]
    [InlineData("http://h:8080?mail=bob@h.com")]
    [InlineData("http://h:8080#a@b")]
    [InlineData("{\"url\":\"http://h:80\",\"mail\":\"bob@h.com\"}")]
    [InlineData("if (password == other)")]
    [InlineData("if (password != null && password == confirm) return;")]
    [InlineData("if (token === mine) report('muted');")]
    [InlineData("pass: 12, fail: 3")]
    [InlineData("PASSWORD_FILE=/run/x")]
    [InlineData("PASSWORD_MIN_LENGTH=8")]
    [InlineData("TOKEN_URL=https://x")]
    [InlineData("maxToken=5")]
    [InlineData("nextPageToken: \"abc\"")]
    [InlineData("cancellationToken: stop")]
    [InlineData("CancellationToken = source.Token")]
    [InlineData("first_pass=3")]
    [InlineData("InPass = true")]
    [InlineData("YouTubeApiKey = source.YouTubeApiKey")]
    [InlineData("ApiKey { get; set; } = \"\";")]
    [InlineData("draft.LlmApiKey = Read(source);")]
    [InlineData("_apiKey = apiKey;")]
    [InlineData("async token => await work(token)")]
    [InlineData("Step.Password => draft.Password.Length")]
    [InlineData("waiting[token] = done")]
    [InlineData("SET PASSWORD FOR bob")]
    [InlineData("the secret 'sauce'")]
    [InlineData("| Password | Description |")]
    [InlineData("**Password:** the one you chose")]
    [InlineData("* `DB_API_KEY`: the key of the database")]
    [InlineData("<param name=\"apiKey\">Reads the key at each search.</param>")]
    [InlineData("<data name=\"Password\"><value>Password</value></data>")]
    [InlineData("sqlplus bob@db @scripts/a.sql")]
    [InlineData("curl -u bob https://h:8080/x")]
    [InlineData("hf_transfer and AIza")]
    // The review of those fixes (2026-12-31)
    [InlineData("find /var/lib/mysql -type f -print")]
    [InlineData("find /var/lib/mysql -path x -prune")]
    [InlineData("gain exp and/or items")]
    [InlineData("exp n/a")]
    [InlineData("sqlplus scripts/report.sql")]
    [InlineData("curl isn't here\nline two\nisn't docker run -u 1000:1000 img")]
    [InlineData("\"use\": \"curl\",\n\"run\": \"docker run -u 1000:1000 img\"")]
    public void TheirHarmlessNeighbors_Stay(string text)
    {
        Assert.Equal(text, ToolRedaction.Text(text));
        Assert.Equal(text, ToolRedaction.Prose(text));
        Assert.Equal(text, ToolRedaction.Data(text));
    }

    /// <summary>
    /// The review of the last-15 review's fixes (2026-12-31): JSON whose values are cut, open or end where the string does. Nothing is thrown, no secret
    /// stands behind its placeholder, the JSON is still JSON, and a second run changes nothing.
    /// </summary>
    [Theory]
    [InlineData("{\"log\":\"password=\\u0022SECRETpw\",\"n\":1}")]
    [InlineData("{\"cmd\":\"app --password \\u0022SECRETpw and\",\"n\":1}")]
    [InlineData("{\"it\":\"don\\u0027t\",\"cmd\":\"docker login -p \\\"SECRETpw\",\"n\":1}")]
    [InlineData("{\"log\":\"Server=x;Password=\\u0022SECRETa\\\\\\u0022;User=bob;Pwd=\\u0022SECRETb\\u0022\",\"n\":1}")]
    [InlineData("{\"log\":\"password: \\u0027it\\\\\\u0027sSECRET\\u0027\",\"n\":1}")]
    [InlineData("{\"log\":\"api_key: SECRETdmFsdWU=\",\"n\":1}")]
    [InlineData("{\"log\":\"**Password:** SECRET1\",\"n\":1}")]
    [InlineData("{\"log\":\"| Password | SECRET1 | b\",\"n\":1}")]
    [InlineData("{\"log\":\"name: password, value: SECRET1\",\"n\":1}")]
    [InlineData("{\"cmd\":\"curl -H 'Cookie: sid=SECRET1; b=2\",\"n\":1}")]
    [InlineData("{\"note\":\"the `Cookie: sid=SECRET1 header\",\"n\":1}")]
    [InlineData("{\"log\":\"-----BEGIN PGP PRIVATE KEY BLOCK-----\\nVersion: x\\n\\n" + KeyLine + "\\n" + KeyLine + "\",\"n\":1}")]
    [InlineData("{\"log\":\"-----BEGIN RSA PRIVATE KEY-----\\nProc-Type: 4,ENCRYPTED\\nDEK-Info: AES-128-CBC,AB12\\n\\n" + KeyLine + "\\n" + KeyLine + "\\n" + KeyLine + "\",\"n\":1}")]
    public void InAnOpenString_TheSecretGoes_AndASecondRunChangesNothing(string json)
    {
        foreach (var redact in new Func<string, string>[] { ToolRedaction.Text, ToolRedaction.Prose, ToolRedaction.Data })
        {
            string shown = redact(json);
            Assert.DoesNotContain("SECRET", shown, StringComparison.Ordinal);
            Assert.Contains(ToolRedaction.Placeholder, shown, StringComparison.Ordinal);
            using var read = JsonDocument.Parse(shown);
            Assert.Equal(1, read.RootElement.GetProperty("n").GetInt32());
            Assert.Equal(shown, redact(shown));
        }
    }

    /// <summary>An empty value at a string's end (2026-12-31): the rules threw, or took the JSON behind it.</summary>
    [Theory]
    [InlineData("password=\\u0022")]
    [InlineData("{\"command\":\"Write-Host \\u0022Password: \\u0022\"}")]
    [InlineData("{\"command\":\"sqlcmd -P \\u0022\"}")]
    [InlineData("{\"log\":\"DB_PASSWORD=\",\"n\":1}")]
    public void AnEmptyValueAtTheEnd_IsNoTrouble(string text)
    {
        foreach (var redact in new Func<string, string>[] { ToolRedaction.Text, ToolRedaction.Prose, ToolRedaction.Data })
        {
            string shown = redact(text);
            if (text[0] == '{')
            {
                JsonDocument.Parse(shown).Dispose();
            }
        }

        Assert.Equal("{\"log\":\"DB_PASSWORD=\",\"n\":1}", ToolRedaction.Text("{\"log\":\"DB_PASSWORD=\",\"n\":1}"));   // nothing to hide
    }

    [Theory]
    [InlineData("const password: string = 'x1';", "const password: string = <redacted>;")]
    [InlineData("password := \"x1\"", "password := <redacted>")]
    [InlineData("password: [\"x1\"]", "password: [<redacted>]")]
    [InlineData("PGPASSWORD=x1 psql -h db -U bob -c \"drop table t\"", "PGPASSWORD=<redacted> psql -h db -U bob -c \"drop table t\"")]
    [InlineData("DB_PASSWORD=x1 ./deploy.sh --region us && rm -rf build", "DB_PASSWORD=<redacted> ./deploy.sh --region us && rm -rf build")]
    [InlineData("export TOKEN=x1; curl https://a/b", "export TOKEN=<redacted>; curl https://a/b")]
    [InlineData("DB_PASSWORD=we use node here", "DB_PASSWORD=<redacted>")]
    [InlineData("sqlplus scott/tiger@db", "sqlplus scott/<redacted>@db")]
    [InlineData("exp scott/tiger file=x", "exp scott/<redacted> file=x")]
    [InlineData("rman target sys/x1", "rman target sys/<redacted>")]
    [InlineData("docker exec mysql mysql -px1", "docker exec mysql mysql -p<redacted>")]
    [InlineData("/usr/bin/mysql -uroot -px1 shop", "/usr/bin/mysql -uroot -p<redacted> shop")]
    [InlineData("postgres://bob:12#x1@host", "postgres://bob:<redacted>@host")]
    public void WhatStandsBehindASecret_Stays_AndASecondRunChangesNothing(string text, string expected)
    {
        foreach (var redact in new Func<string, string>[] { ToolRedaction.Text, ToolRedaction.Prose })
        {
            Assert.Equal(expected, redact(text));
            Assert.Equal(expected, redact(expected));
        }
    }

    /// <summary>The short switches are <see cref="ToolRedaction.Text"/>'s alone, by design.</summary>
    [Theory]
    [InlineData("docker run -p 80:80 img")]
    [InlineData("mkdir -p out")]
    [InlineData("dotnet build -p:Configuration=Release")]
    [InlineData("msbuild /p:Configuration=Release a.sln")]
    [InlineData("docker run -p 8080:80 img")]
    [InlineData("mkdir -p src/app")]
    [InlineData("cp -p a b")]
    [InlineData("mvn -P release")]
    [InlineData("mysql -p shop")]
    [InlineData("docker run --name mysql -p3306:3306 mysql:8")]
    [InlineData("tar -C /var/lib/mysql -pxzf b.tgz")]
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
        // 2026-12-30: the next field of a connection string or a query, a line under a text block, an escaped quote and a list's brackets.
        Assert.Equal("Password=<redacted>;Server=x", ToolRedaction.Text("Password=x1;Server=x"));
        Assert.Equal("password=<redacted>&page=2", ToolRedaction.Text("password=x1&page=2"));
        Assert.Equal("CREATE SECRET s (TYPE s3, KEY_ID 'x', SECRET <redacted>); a secret 'sauce'", ToolRedaction.Text("CREATE SECRET s (TYPE s3, KEY_ID 'x', SECRET 'k1'); a secret 'sauce'"));
        Assert.Equal("\"auth\": \"basic\"", ToolRedaction.Text("\"auth\": \"basic\""));
        Assert.Equal("password: |\n  <redacted>\nport: 1", ToolRedaction.Text("password: |\n  x1\n  x2\nport: 1"));
        Assert.Equal("{\"cmd\":\"app --password \\\"<redacted>\\\" -v\"}", ToolRedaction.Text("{\"cmd\":\"app --password \\\"x1\\\" -v\"}"));
        Assert.Equal("{\"cmd\":\"app --password \\u0022<redacted>\\u0022 -v\"}", ToolRedaction.Text("{\"cmd\":\"app --password \\u0022x1\\u0022 -v\"}"));
        Assert.Equal("[Bearer <redacted>] Accept", ToolRedaction.Text("map[Authorization:[Bearer x1] Accept")[18..]);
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
        TimeNearMisses(piece, 2_000_000, TimeSpan.FromSeconds(30));
    }

    /// <summary>The last-15 review's new rules (2026-12-30), over a fifth of that: reading on from every place would still take minutes.</summary>
    [Theory]
    [InlineData("Cookie: a=\"")]
    [InlineData("\"Cookie: a=")]
    [InlineData("\\\"Cookie: a=\\\"")]
    [InlineData("Authorization: Digest a=\"")]
    [InlineData("\"mysql\",")]
    [InlineData("\"curl\",\"-u\",")]
    [InlineData("mysql \"a")]
    [InlineData("docker login ")]
    [InlineData("redis-cli -b ")]
    [InlineData("sqlplus -a 1 ")]
    [InlineData("htpasswd -b -a 1 ")]
    [InlineData("\"a:b\" | ")]
    [InlineData("CREATE SECRET (")]
    [InlineData("CREATE DATABASE LINK ")]
    [InlineData("IDENTIFIED BY <redacted> REPLACE ")]
    [InlineData("\nENV a_")]
    [InlineData("Add(\"a_")]
    [InlineData("password: |\n")]
    [InlineData("name: password\n")]
    [InlineData("\"name\":\"password\",")]
    [InlineData("\"auth\":\"a")]
    [InlineData("| a_")]
    [InlineData("<a name=\"password\">a")]
    [InlineData("<key>password</key><string>")]
    [InlineData("aPassword")]
    [InlineData("Aa1")]
    [InlineData("password=a(")]
    [InlineData("\npassword=a,")]
    [InlineData("\na_b_")]
    [InlineData("password=\\u0022a\\u0022")]
    [InlineData("--aPassword ")]
    [InlineData("curl \\\n")]
    [InlineData("curl \"a\" 'b' ")]              // 2026-12-31: a text in quotes read two ways took for ever
    [InlineData("\"a\" 'b' \"c\" ")]
    [InlineData("mysql \"a\" 'b' ")]
    [InlineData("'Cookie: a=1 ")]
    [InlineData("password=\\\"a\\\\\\\"; ")]
    [InlineData("**Password:** a\\\\1")]
    [InlineData("net use \\\\a\\b ")]
    public void ALongBodyOfTheNewRulesNearMisses_IsQuick(string piece) => TimeNearMisses(piece, 400_000, TimeSpan.FromSeconds(15));

    private static void TimeNearMisses(string piece, int length, TimeSpan most)
    {
        string body = string.Concat(Enumerable.Repeat(piece, length / piece.Length));
        ToolRedaction.Text(piece);
        ToolRedaction.Data(piece);
        var watch = Stopwatch.StartNew();
        ToolRedaction.Text(body);
        var text = watch.Elapsed;
        ToolRedaction.Data(body);
        Assert.True(watch.Elapsed < most, $"Text {text.TotalSeconds:0.0} s, both {watch.Elapsed.TotalSeconds:0.0} s");
    }
}
