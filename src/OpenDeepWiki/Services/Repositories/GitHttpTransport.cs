using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Text;
using LibGit2Sharp;

namespace OpenDeepWiki.Services.Repositories;

/// <summary>
/// libgit2 默认 HTTP 传输会自行解析域名，无法绑定到已校验的地址。为每次只读 Git 操作分配
/// 独立的传输 URL，仅由对应的 HttpClient 发送 smart HTTP 请求，不修改全局 http/https 行为。
/// </summary>
internal sealed class GitHttpTransport : RpcSmartSubtransport
{
    private static readonly ConcurrentDictionary<string, Session> Sessions = new();

    static GitHttpTransport() => GlobalSettings.RegisterSmartSubtransport<GitHttpTransport>("odw");

    internal sealed class Session : IDisposable
    {
        internal string Url { get; } = $"odw://{Guid.NewGuid():N}/repo.git";
        internal HttpClient Client { get; }
        internal CancellationToken CancellationToken { get; }

        internal Session(Uri url, HttpMessageHandler handler, UsernamePasswordCredentials? credentials, CancellationToken cancellationToken)
        {
            CancellationToken = cancellationToken;
            Client = new HttpClient(handler) { BaseAddress = new Uri(url.AbsoluteUri.TrimEnd('/') + "/") };
            Client.DefaultRequestHeaders.UserAgent.ParseAdd("git/OpenDeepWiki");
            if (credentials != null)
            {
                var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{credentials.Username}:{credentials.Password}"));
                Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", basic);
            }
            Sessions[Url] = this;
        }

        internal void Fetch(Repository repo, IEnumerable<string> refSpecs)
        {
            // LibGit2Sharp 0.32 的 Commands.Fetch 会先将 URL 当作远端名称查找，不能直接传入自定义 URL。
            // 使用独立的临时 remote，不改写已有 origin，也不从工作区配置读取目标地址。
            var name = $"odw-{Guid.NewGuid():N}";
            repo.Network.Remotes.Add(name, Url);
            try
            {
                Commands.Fetch(repo, name, refSpecs, new FetchOptions(), null);
            }
            finally
            {
                repo.Network.Remotes.Remove(name);
            }
        }

        public void Dispose()
        {
            Sessions.TryRemove(Url, out _);
            Client.Dispose();
        }
    }

    protected override SmartSubtransportStream Action(string url, GitSmartSubtransportAction action)
    {
        if (!Sessions.TryGetValue(url, out var session) ||
            action is not (GitSmartSubtransportAction.UploadPackList or GitSmartSubtransportAction.UploadPack))
        {
            throw new InvalidOperationException("无效的 Git 传输请求");
        }
        return new HttpStream(this, session, action == GitSmartSubtransportAction.UploadPackList);
    }

    private sealed class HttpStream(GitHttpTransport transport, Session session, bool listRefs)
        : SmartSubtransportStream(transport)
    {
        private readonly MemoryStream _body = new();
        private readonly byte[] _buffer = new byte[16384];
        private readonly CancellationTokenSource _readTimeout = CancellationTokenSource.CreateLinkedTokenSource(session.CancellationToken);
        private HttpResponseMessage? _response;
        private Stream? _stream;

        public override int Write(Stream dataStream, long length)
        {
            dataStream.CopyTo(_body);
            return 0;
        }

        public override int Read(Stream dataStream, long length, out long bytesRead)
        {
            if (_stream == null)
            {
                using var request = listRefs
                    ? new HttpRequestMessage(HttpMethod.Get, "info/refs?service=git-upload-pack")
                    : new HttpRequestMessage(HttpMethod.Post, "git-upload-pack");
                if (!listRefs)
                {
                    _body.Position = 0;
                    request.Content = new StreamContent(_body);
                    request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/x-git-upload-pack-request");
                }
                // libgit2 以同步回调读写，仓库 pack 按需读取，不将整个仓库缓冲到内存。
                _response = session.Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, session.CancellationToken)
                    .GetAwaiter().GetResult();
                _response.EnsureSuccessStatusCode();
                _stream = _response.Content.ReadAsStream(session.CancellationToken);
            }

            var buffer = _buffer.AsMemory(0, (int)Math.Min(length, _buffer.Length));
            // ResponseHeadersRead 只为响应头设置超时，流式下载需单独限制每次等待数据的时间。
            _readTimeout.CancelAfter(session.Client.Timeout);
            var count = _stream.ReadAsync(buffer, _readTimeout.Token).AsTask().GetAwaiter().GetResult();
            _readTimeout.CancelAfter(Timeout.InfiniteTimeSpan);
            dataStream.Write(buffer.Span[..count]);
            bytesRead = count;
            return 0;
        }

        protected override void Free()
        {
            _readTimeout.Dispose();
            _response?.Dispose();
            _body.Dispose();
            base.Free();
        }
    }
}
