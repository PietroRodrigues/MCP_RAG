using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RAG.Host.Security.Configuration;

namespace RAG.Host.Security.Middleware;

/// <summary>
/// Proteção contra DNS rebinding para nomes DNS.
/// - Literais IP: não são rebinding DNS; HostValidation controla permissão.
/// - Hostnames locais explícitos (localhost/.localhost) ou explicitamente permitidos: permitidos.
/// - Hostnames DNS: resolve e bloqueia se algum IP cair em faixa bloqueada; falha de resolução bloqueia.
/// </summary>
public sealed class DnsRebindingProtectionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly DnsRebindingOptions _options;
    private readonly HostValidationOptions _hostOptions;
    private readonly ILogger<DnsRebindingProtectionMiddleware> _logger;
    private readonly List<IPNetwork> _blockedNetworks;

    public DnsRebindingProtectionMiddleware(
        RequestDelegate next,
        IOptions<RagAuthenticationOptions> options,
        ILogger<DnsRebindingProtectionMiddleware> logger)
    {
        _next = next ?? throw new ArgumentNullException(nameof(next));
        var all = options?.Value ?? throw new ArgumentNullException(nameof(options));
        _options = all.DnsRebinding;
        _hostOptions = all.HostValidation;
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _blockedNetworks = ParseNetworks(_options.BlockedIpRanges);
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (!_options.Enabled)
        {
            await _next(context);
            return;
        }

        var host = context.Request.Host.Host;
        if (string.IsNullOrWhiteSpace(host))
        {
            await _next(context);
            return;
        }

        var hostOnly = NormalizeHost(host);

        // Literal IP não é vetor de DNS rebinding; validação de Host decide.
        if (IPAddress.TryParse(hostOnly, out _))
        {
            await _next(context);
            return;
        }

        if (IsExplicitlyAllowedHostName(hostOnly))
        {
            await _next(context);
            return;
        }

        IPAddress[] addresses;
        try
        {
            addresses = await Dns.GetHostAddressesAsync(hostOnly, context.RequestAborted);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Falha ao resolver host '{Host}' para validação DNS rebinding.", hostOnly);
            await RejectAsync(context, host, null, "falha de resolução DNS");
            return;
        }

        if (addresses.Length == 0)
        {
            await RejectAsync(context, host, null, "host sem resolução");
            return;
        }

        foreach (var address in addresses)
        {
            var normalized = NormalizeIp(address);
            if (IsBlocked(normalized))
            {
                await RejectAsync(context, host, normalized, "resolve para faixa bloqueada");
                return;
            }
        }

        await _next(context);
    }

    private bool IsExplicitlyAllowedHostName(string hostOnly)
    {
        // Nomes locais reservados (RFC 6761) - não são vetor de DNS rebinding.
        if (hostOnly.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
            hostOnly.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase))
            return true;

        foreach (var allowed in _hostOptions.AllowedHosts ?? [])
        {
            var normalizedAllowed = NormalizeHost(allowed);
            if (string.IsNullOrWhiteSpace(normalizedAllowed))
                continue;
            if (normalizedAllowed.StartsWith("*.", StringComparison.Ordinal))
                continue;
            if (string.Equals(normalizedAllowed, hostOnly, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private bool IsBlocked(IPAddress address)
    {
        var normalized = NormalizeIp(address);
        foreach (var network in _blockedNetworks)
        {
            if (network.Contains(normalized))
                return true;
        }
        return false;
    }

    private static string NormalizeHost(string host)
    {
        var h = host.Trim().TrimEnd('.');
        if (h.StartsWith('[') && h.EndsWith(']'))
            h = h[1..^1];
        if (IPAddress.TryParse(h, out _))
            return h;
        var idx = h.LastIndexOf(':');
        if (idx > 0 && h.Count(c => c == ':') == 1)
            h = h[..idx];
        return h;
    }

    private static IPAddress NormalizeIp(IPAddress address)
        => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;

    private async Task RejectAsync(HttpContext context, string host, IPAddress? blockedIp, string reason)
    {
        _logger.LogWarning("DNS rebinding bloqueado: host '{Host}' ({Reason}){Ip}.", host, reason, blockedIp is null ? string.Empty : $" ip={blockedIp}");
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        context.Response.ContentType = "text/plain; charset=utf-8";
        await context.Response.WriteAsync("Acesso negado: host inválido para proteção contra DNS rebinding.", context.RequestAborted);
    }

    private static List<IPNetwork> ParseNetworks(IEnumerable<string> cidrStrings)
    {
        var networks = new List<IPNetwork>();
        foreach (var cidr in cidrStrings ?? [])
        {
            if (IPNetwork.TryParse(cidr, out var network))
                networks.Add(network);
        }
        return networks;
    }
}

internal readonly struct IPNetwork
{
    private readonly IPAddress _networkAddress;
    private readonly byte[] _mask;

    public static bool TryParse(string cidr, out IPNetwork network)
    {
        network = default;
        if (string.IsNullOrWhiteSpace(cidr)) return false;
        var parts = cidr.Split('/');
        if (parts.Length != 2) return false;
        if (!IPAddress.TryParse(parts[0].Trim(), out var address)) return false;
        if (!int.TryParse(parts[1], out var prefixLength)) return false;
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        var maxPrefix = address.AddressFamily == AddressFamily.InterNetworkV6 ? 128 : 32;
        if (prefixLength < 0 || prefixLength > maxPrefix) return false;
        network = new IPNetwork(address, prefixLength);
        return true;
    }

    private IPNetwork(IPAddress address, int prefixLength)
    {
        _networkAddress = address;
        _mask = CreateMask(address.AddressFamily, prefixLength);
    }

    public bool Contains(IPAddress address)
    {
        var normalized = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        if (normalized.AddressFamily != _networkAddress.AddressFamily) return false;
        var addrBytes = normalized.GetAddressBytes();
        var netBytes = _networkAddress.GetAddressBytes();
        for (int i = 0; i < addrBytes.Length; i++)
        {
            if ((addrBytes[i] & _mask[i]) != (netBytes[i] & _mask[i]))
                return false;
        }
        return true;
    }

    private static byte[] CreateMask(AddressFamily family, int prefixLength)
    {
        var byteLength = family == AddressFamily.InterNetworkV6 ? 16 : 4;
        var mask = new byte[byteLength];
        var fullBytes = prefixLength / 8;
        var remainingBits = prefixLength % 8;
        for (int i = 0; i < fullBytes; i++) mask[i] = 0xFF;
        if (remainingBits > 0 && fullBytes < byteLength)
            mask[fullBytes] = (byte)(0xFF << (8 - remainingBits));
        return mask;
    }
}
