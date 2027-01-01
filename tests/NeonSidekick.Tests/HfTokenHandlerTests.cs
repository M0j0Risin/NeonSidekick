using System.Net;
using System.Net.Sockets;
using System.Text;
using NeonSidekick.Diagnostics;
using NeonSidekick.HuggingFace;
using NeonSidekick.Speech;
using NeonSidekick.Tests.Fakes;

namespace NeonSidekick.Tests;

/// <summary>
/// The embedded models' downloads with the Hugging Face access token (2026-12-31, the user's pick: gated models install): only after a refusal,
/// only to huggingface.co, kept for the file's later requests, each refusal its own sentence, and never in the log.
/// </summary>
public class HfTokenHandlerTests : IDisposable
{
    private const string Url = "https://huggingface.co/owner/gated/resolve/abc/model.gguf";
    private const string Token = "hf_secret_token";

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));
    private readonly StubHttpMessageHandler _http = new();

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private static HttpResponseMessage Refuse(HttpStatusCode status, string? code = "GatedRepo", string? message = null)
    {
        var response = new HttpResponseMessage(status) { Content = new ByteArrayContent([]) };
        if (code is not null)
        {
            response.Headers.TryAddWithoutValidation("X-Error-Code", code);
        }

        if (message is not null)
        {
            response.Headers.TryAddWithoutValidation("X-Error-Message", message);
        }

        return response;
    }

    private static HttpResponseMessage Serve(byte[] body, HttpRequestMessage request)
    {
        if (request.Headers.Range?.Ranges.Single() is not { } range)
        {
            return StubHttpMessageHandler.Bytes(HttpStatusCode.OK, body);
        }

        int from = (int)(range.From ?? 0), to = (int)(range.To ?? body.Length - 1);
        var part = StubHttpMessageHandler.Bytes(HttpStatusCode.PartialContent, body[from..(to + 1)]);
        part.Content.Headers.ContentRange = new System.Net.Http.Headers.ContentRangeHeaderValue(from, to, body.Length);
        return part;
    }

    private void Gated(byte[] body, string url = Url) => _http.Map(url, (request, _) => Task.FromResult(
        request.Headers.Authorization?.ToString() == "Bearer " + Token ? Serve(body, request) : Refuse(HttpStatusCode.Unauthorized)));

    private ModelStore Store(Func<string?> token) =>
        new(_dir, HfTokenHandler.Client(new HttpClient(_http), token), "EmbeddedLlm") { AvailableBytes = _ => null, ParallelMinimumBytes = 1 };

    private ModelSpec Spec(byte[] body, int connections = 1, string url = Url) =>
        new("test model", Path.Combine(_dir, "model.gguf"), new Uri(url), body.Length, ModelFormat.Gguf, FakeModelFiles.Sha256(body), Resumable: true, connections);

    [Fact]
    public async Task AGatedFile_IsAskedForAgainWithTheToken_TheNextRequestCarriesItAtOnce_TheLogNever()
    {
        byte[] body = FakeModelFiles.GgufBytes(4000);
        Gated(body);
        var log = new List<string>();
        void Keep(DiagnosticEvent entry) => log.Add(entry.Message);
        DiagnosticLog.Emitted += Keep;
        try
        {
            using var client = HfTokenHandler.Client(new HttpClient(_http), () => Token);
            Assert.Equal(body, await client.GetByteArrayAsync(Url));
            Assert.Equal([null, "Bearer " + Token], _http.Requests.Select(r => r.Authorization));
            Assert.Equal(body, await client.GetByteArrayAsync(Url));
            Assert.Equal([null, "Bearer " + Token, "Bearer " + Token], _http.Requests.Select(r => r.Authorization));
        }
        finally
        {
            DiagnosticLog.Emitted -= Keep;
        }

        Assert.DoesNotContain(log, l => l.Contains(Token, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(ModelStore.ParallelConnections)]
    public async Task ADownload_OnOneStreamOrInParts_EndsWhole_AndAResumeGoesOn(int connections)
    {
        byte[] body = FakeModelFiles.GgufBytes(80_000);
        Gated(body);
        Directory.CreateDirectory(_dir);
        if (connections == 1)
        {
            await File.WriteAllBytesAsync(ModelStore.PartialPath(Path.Combine(_dir, "model.gguf")), body[..1000]);   // a pause's bytes
        }

        var result = await Store(() => Token).EnsureAsync(Spec(body, connections), null, null, CancellationToken.None);

        Assert.True(result.Ok, result.Detail);
        Assert.Equal(body, await File.ReadAllBytesAsync(Path.Combine(_dir, "model.gguf")));
        Assert.Contains(_http.Requests, r => r.Authorization == "Bearer " + Token);
    }

    /// <summary>What is missing decides the sentence, in place of <c>HTTP 401 from …</c>; a parallel download doesn't try a refusal again.</summary>
    [Theory]
    [InlineData(null, 401, null, HfText.GatedNoToken)]
    [InlineData(Token, 403, null, HfText.GatedNoAccess)]
    [InlineData(Token, 401, "You must have access to it and be authenticated to access it. Please log in.", HfText.GatedTokenRefused)]
    [InlineData(Token, 401, HfHub.InvalidCredentials, HfText.GatedTokenRefused)]
    public async Task ARefusal_SaysWhatIsMissing(string? token, int status, string? message, string expected)
    {
        byte[] body = FakeModelFiles.GgufBytes(4000);
        _http.Map(Url, (_, _) => Task.FromResult(Refuse((HttpStatusCode)status, message: message)));

        var one = await Store(() => token).EnsureAsync(Spec(body), null, null, CancellationToken.None);
        int asked = _http.Requests.Count;
        var parts = await Store(() => token).EnsureAsync(Spec(body, connections: 2), null, null, CancellationToken.None);

        Assert.Equal((false, expected), (one.Ok, one.Detail));
        Assert.Equal((false, expected), (parts.Ok, parts.Detail));
        Assert.Equal(token is null ? 1 : 2, asked);
        Assert.InRange(_http.Requests.Count - asked, 1, token is null ? 2 : 4);   // once a part, never the three tries
    }

    /// <summary>
    /// A refusal that isn't about the model's terms keeps its own status (2027-01-01, the last-10 review's second series, its #31: a proxy's 403 sent the user to
    /// accept terms that weren't there). The Hub's 401 with no code is a gated file's.
    /// </summary>
    [Theory]
    [InlineData(403, null, false)]
    [InlineData(403, "DisabledRepo", false)]
    [InlineData(401, "SomethingNew", false)]
    [InlineData(401, null, true)]
    public async Task ARefusal_ThatIsNotTheTerms_ShowsItsStatus(int status, string? code, bool gated)
    {
        _http.Map(Url, (_, _) => Task.FromResult(Refuse((HttpStatusCode)status, code)));
        var result = await Store(() => Token).EnsureAsync(Spec(FakeModelFiles.GgufBytes(4000)), null, null, CancellationToken.None);
        Assert.False(result.Ok);
        if (gated)
        {
            Assert.Equal(HfText.GatedNoAccess, result.Detail);
        }
        else
        {
            Assert.Contains(status.ToString(System.Globalization.CultureInfo.InvariantCulture), result.Detail, StringComparison.Ordinal);
        }
    }

    /// <summary>Another host's 401, or a plain http address, never gets the token; nor does a file that needs none.</summary>
    [Theory]
    [InlineData("https://github.com/ggml-org/llama.cpp/releases/download/b1/x.zip", 401)]
    [InlineData("https://cdn-lfs.huggingface.co/x", 403)]
    [InlineData("http://huggingface.co/x", 401)]
    [InlineData("https://huggingface.co:8443/x", 401)]
    [InlineData("https://huggingface.co/open/resolve/abc/model.gguf", 200)]
    public async Task TheToken_GoesNowhereElse(string url, int status)
    {
        _http.Map(url, (_, _) => Task.FromResult(status == 200 ? StubHttpMessageHandler.Bytes(HttpStatusCode.OK, [1]) : Refuse((HttpStatusCode)status)));
        using var client = HfTokenHandler.Client(new HttpClient(_http), () => Token);
        using var response = await client.GetAsync(url);
        Assert.Equal(status, (int)response.StatusCode);   // as it came: ModelStore's own HTTP line
        Assert.Null(Assert.Single(_http.Requests).Authorization);
    }

    /// <summary>
    /// A renamed repository redirects within huggingface.co, where .NET drops the token: the second try goes straight to the address that refused.
    /// </summary>
    [Fact]
    public async Task ARenamedRepositorysFile_IsAskedForAtItsNewAddress()
    {
        const string renamed = "https://huggingface.co/owner/renamed/resolve/abc/model.gguf";
        byte[] body = FakeModelFiles.GgufBytes(4000);
        _http.Map(Url, (_, _) =>
        {
            // What the inner client hands back after following the redirect: the new address's refusal, named on the response.
            var refused = Refuse(HttpStatusCode.Unauthorized);
            refused.RequestMessage = new HttpRequestMessage(HttpMethod.Get, renamed);
            return Task.FromResult(refused);
        });
        Gated(body, renamed);
        using var client = HfTokenHandler.Client(new HttpClient(_http), () => Token);
        Assert.Equal(body, await client.GetByteArrayAsync(Url));
        Assert.Equal(body, await client.GetByteArrayAsync(Url));
        Assert.Equal([(Url, null), (renamed, "Bearer " + Token), (renamed, "Bearer " + Token)], _http.Requests.Select(r => (r.Uri.AbsoluteUri, r.Authorization)));
    }

    /// <summary>The rule the handler leans on: .NET's own redirect carries no Authorization header, to another address on the same host even.</summary>
    [Fact]
    public async Task DotNetsRedirect_DropsTheAuthorizationHeader()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var seen = new List<string>();
        var serving = Task.Run(async () =>
        {
            foreach (string answer in new[] { "HTTP/1.1 302 Found\r\nLocation: /cdn\r\nContent-Length: 0\r\nConnection: close\r\n\r\n", "HTTP/1.1 200 OK\r\nContent-Length: 0\r\nConnection: close\r\n\r\n" })
            {
                using var client = await listener.AcceptTcpClientAsync();
                var stream = client.GetStream();
                var head = new StringBuilder();
                var buffer = new byte[4096];
                while (!head.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
                {
                    head.Append(Encoding.ASCII.GetString(buffer, 0, await stream.ReadAsync(buffer)));
                }

                seen.Add(head.ToString());
                await stream.WriteAsync(Encoding.ASCII.GetBytes(answer));
            }
        });

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        using var request = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{port}/file");
        request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + Token);
        using var response = await http.SendAsync(request);
        await serving.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(Token, seen[0]);
        Assert.StartsWith("GET /cdn", seen[1]);
        Assert.DoesNotContain(Token, seen[1]);
    }
}
