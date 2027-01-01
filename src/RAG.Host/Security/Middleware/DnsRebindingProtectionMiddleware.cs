using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using RAG.Host.Security.Configuration;

namespace RAG.Host.Security.Middleware;

/// <summary>
/// Middleware de proteção contra DNS Rebinding.
/// Bloqueia requisições onde o Host header resolve para IPs privados/locais não autorizados.
/// </summary>
public sealed class DnsRebindingProtectionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly DnsRebindingOptions _options;
    private readonly ILogger<DnsRebindingProtectionMiddleware> _logger;
    private readonly List<IPNetwork> _blockedNetworks;

    public DnsRebindingProtectionMiddleware(
        RequestDelegate next,
        IOptions<RagAuthenticationOptions> options,
        ILogger<DnsRebindingProtectionMiddleware> logger)
    {
        _next = next ?? throw new ArgumentNullException(nameof(next));
        _options = options.Value.DnsRebinding;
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
            await _next(context); // HostValidationMiddleware já trata
            return;
        }

        // Remove porta se presente
        var hostOnly = host.Split(':')[0];

        // Se já é IP, verifica diretamente
        if (IPAddress.TryParse(hostOnly, out var ip))
        {
            if (IsBlocked(ip))
            {
                await RejectRequest(context, host, ip);
                return;
            }

            await _next(context);
            return;
        }

        // Se é hostname, resolve e verifica IPs
        try
        {
            var addresses = await Dns.GetHostAddressesAsync(hostOnly, context.RequestAborted);
            
            foreach (var address in addresses)
            {
                if (IsBlocked(address))
                {
                    await RejectRequest(context, host, address);
                    return;
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Falha ao resolver host '{Host}' para validação DNS Rebinding.", host);
            // Em caso de falha de DNS, permite (fail-open para não quebrar legitimo)
            // Mas loga para auditoria
        }

        await _next(context);
    }

    private bool IsBlocked(IPAddress address)
    {
        foreach (var network in _blockedNetworks)
        {
            if (network.Contains(address))
                return true;
        }
        return false;
    }

    private async Task RejectRequest(HttpContext context, string host, IPAddress blockedIp)
    {
        _logger.LogWarning("DNS Rebinding detectado: Host '{Host}' resolve para IP bloqueado '{BlockedIp}'.", host, blockedIp);
        context.Response.StatusCode = 403;
        await context.Response.WriteAsync("Acesso negado: host resolve para endereço de rede não autorizado.", context.RequestAborted);
    }

    private static List<IPNetwork> ParseNetworks(IEnumerable<string> cidrStrings)
    {
        var networks = new List<IPNetwork>();
        foreach (var cidr in cidrStrings)
        {
            if (IPNetwork.TryParse(cidr, out var network))
            {
                networks.Add(network);
            }
        }
        return networks;
    }
}

/// <summary>
/// Representa uma rede IP (CIDR) para verificação de contenção.
/// </summary>
internal readonly struct IPNetwork
{
    private readonly IPAddress _networkAddress;
    private readonly int _prefixLength;
    private readonly byte[] _mask;

    public IPAddress NetworkAddress => _networkAddress;

    public int PrefixLength => _prefixLength;

    public static bool TryParse(string cidr, out IPNetwork network)
    {
        network = default;
        if (string.IsNullOrWhiteSpace(cidr))
            return false;

        var parts = cidr.Split('/');
        if (parts.Length != 2)
            return false;

        if (!IPAddress.TryParse(parts[0], out var address))
            return false;

        if (!int.TryParse(parts[1], out var prefixLength))
            return false;

        if (prefixLength < 0 || prefixLength > (address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 ? 128 : 32))
            return false;

        network = new IPNetwork(address, prefixLength);
        return true;
    }

    private IPNetwork(IPAddress address, int prefixLength)
    {
        _networkAddress = address;
        _prefixLength = prefixLength;
        _mask = CreateMask(address.AddressFamily, prefixLength);
    }

    public bool Contains(IPAddress address)
    {
        if (address.AddressFamily != _networkAddress.AddressFamily)
            return false;

        var addrBytes = address.GetAddressBytes();
        var netBytes = _networkAddress.GetAddressBytes();

        for (int i = 0; i < addrBytes.Length; i++)
        {
            if ((addrBytes[i] & _mask[i]) != (netBytes[i] & _mask[i]))
                return false;
        }
        return true;
    }

    private static byte[] CreateMask(System.Net.Sockets.AddressFamily family, int prefixLength)
    {
        var byteLength = family == System.Net.Sockets.AddressFamily.InterNetworkV6 ? 16 : 4;
        var mask = new byte[byteLength];
        var fullBytes = prefixLength / 8;
        var remainingBits = prefixLength % 8;

        for (int i = 0; i < fullBytes; i++)
            mask[i] = 0xFF;

        if (remainingBits > 0 && fullBytes < byteLength)
            mask[fullBytes] = (byte)(0xFF << (8 - remainingBits));

        return mask;
    }
}

public static class DnsRebindingProtectionMiddlewareExtensions
{
    public static IApplicationBuilder UseDnsRebindingProtection(this IApplicationBuilder app)
    {
        return app.UseMiddleware<DnsRebindingProtectionMiddleware>();
    }
}