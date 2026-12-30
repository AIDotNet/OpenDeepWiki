using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Options;
using IPNetwork = System.Net.IPNetwork;

namespace OpenDeepWiki.Services.Repositories;

/// <summary>远程 Git 导入专用策略。本地目录和 ZIP 必须走各自的提交入口。</summary>
public sealed class GitUrlPolicy
{
    private static readonly IPNetwork[] PrivateNetworks =
    [
        IPNetwork.Parse("10.0.0.0/8"), IPNetwork.Parse("172.16.0.0/12"), IPNetwork.Parse("192.168.0.0/16"),
        IPNetwork.Parse("fc00::/7")
    ];

    // 回环、链路本地、共享地址、文档/基准测试、组播及保留地址不能通过私有 Git 配置放行。
    private static readonly IPNetwork[] NonPublicNetworks =
    [
        IPNetwork.Parse("0.0.0.0/8"), IPNetwork.Parse("100.64.0.0/10"), IPNetwork.Parse("127.0.0.0/8"),
        IPNetwork.Parse("168.63.129.16/32"), // Azure 平台虚拟 IP
        IPNetwork.Parse("169.254.0.0/16"), IPNetwork.Parse("192.0.0.0/24"), IPNetwork.Parse("192.0.2.0/24"),
        IPNetwork.Parse("192.88.99.0/24"), IPNetwork.Parse("198.18.0.0/15"), IPNetwork.Parse("198.51.100.0/24"),
        IPNetwork.Parse("203.0.113.0/24"), IPNetwork.Parse("224.0.0.0/3"),
        IPNetwork.Parse("2001::/23"), IPNetwork.Parse("2001:db8::/32"), IPNetwork.Parse("2002::/16"),
        IPNetwork.Parse("3fff::/20"), IPNetwork.Parse("fd00:ec2::254/128") // AWS 实例元数据
    ];
    private static readonly IPNetwork GlobalUnicastV6 = IPNetwork.Parse("2000::/3");

    private readonly string[] _privateOrigins;
    private readonly Func<string, CancellationToken, Task<IPAddress[]>> _resolve;

    public GitUrlPolicy(IOptions<RepositoryAnalyzerOptions> options)
        : this(options.Value, Dns.GetHostAddressesAsync) { }

    internal GitUrlPolicy(RepositoryAnalyzerOptions options, Func<string, CancellationToken, Task<IPAddress[]>> resolve)
    {
        _privateOrigins = options.AllowedPrivateGitOrigins;
        _resolve = resolve;
    }

    // GitHub App 只从 api.github.com 获取仓库，不能把客户端传回的 CloneUrl 当作其他导入来源。
    internal static string ValidateGitHubCloneUrl(string gitUrl)
    {
        var uri = Parse(gitUrl);
        if (uri.Scheme != Uri.UriSchemeHttps || uri.IdnHost != "github.com" || !uri.IsDefaultPort)
        {
            throw new InvalidOperationException("GitHub 导入只接受 github.com 的 HTTPS 地址");
        }
        return gitUrl;
    }

    private static Uri Parse(string gitUrl)
    {
        if (!Uri.TryCreate(gitUrl, UriKind.Absolute, out var uri) || !uri.IsWellFormedOriginalString() ||
            uri.Scheme is not ("https" or "http") || uri.Port == 0 || uri.IsLoopback || uri.UserInfo.Length != 0 ||
            uri.HostNameType is not (UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6) ||
            uri.Query.Length != 0 || uri.Fragment.Length != 0 || uri.IdnHost.Contains('%') ||
            gitUrl.Any(c => char.IsControl(c) || char.IsWhiteSpace(c)))
        {
            throw new InvalidOperationException("请输入不含凭据、查询参数或片段的 HTTP(S) Git 地址");
        }
        return uri;
    }

    internal async Task<GitRemote> ResolveAsync(string gitUrl, bool hasCredentials, CancellationToken cancellationToken = default)
    {
        var uri = Parse(gitUrl);
        if (hasCredentials && uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidOperationException("使用仓库凭据时必须使用 HTTPS");
        }

        IPAddress[] addresses;
        try
        {
            addresses = IPAddress.TryParse(uri.IdnHost, out var literal)
                ? [literal]
                : await _resolve(uri.IdnHost, cancellationToken);
        }
        catch (SocketException)
        {
            throw new InvalidOperationException("无法解析 Git 仓库主机");
        }

        var allowPrivate = _privateOrigins.Contains(uri.GetLeftPart(UriPartial.Authority), StringComparer.OrdinalIgnoreCase);
        if (addresses.Length == 0 || addresses.Any(address => IsBlockedAddress(address, allowPrivate)))
        {
            throw new InvalidOperationException("不允许访问该 Git 仓库地址");
        }

        return new GitRemote(uri, addresses);
    }

    private static bool IsBlockedAddress(IPAddress address, bool allowPrivate)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }
        if (NonPublicNetworks.Any(network => network.Contains(address)))
        {
            return true;
        }
        if (PrivateNetworks.Any(network => network.Contains(address)))
        {
            return !allowPrivate;
        }
        return address.AddressFamily == AddressFamily.InterNetworkV6 && !GlobalUnicastV6.Contains(address);
    }
}

internal sealed record GitRemote(Uri Url, IPAddress[] Addresses)
{
    // 固定本次解析结果，保留原域名用于 Host、SNI 和系统证书验证。禁止代理二次解析和跨地址跳转。
    internal SocketsHttpHandler CreateHandler() => new()
    {
        AllowAutoRedirect = false,
        UseProxy = false,
        UseCookies = false,
        ConnectCallback = async (_, cancellationToken) =>
        {
            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(Addresses, Url.Port, cancellationToken);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }
    };
}
