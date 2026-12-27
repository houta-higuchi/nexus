using Microsoft.Extensions.Configuration;
using System.Net;
using System.Text.RegularExpressions;

namespace Nexus.File.IntegrationTests.Cos;

internal sealed class CosTarget
{
    public const string Domain = "cos.ap-shanghai.myqcloud.com";
    public readonly string Bucket;
    public readonly string Host;
    private readonly HashSet<IPAddress> _approved = new HashSet<IPAddress>();

    public CosTarget(string gate, string bucket, string peers, bool proxy)
    {
        if (gate != "isolated-shanghai" || proxy ||
            !Regex.IsMatch(bucket, @"\Anexus-files-test-[1-9][0-9]{8,11}\z"))
            throw new InvalidOperationException();
        Bucket = bucket;
        Host = bucket + "." + Domain;
        foreach (var text in peers.Split(','))
        {
            if (!IPAddress.TryParse(text, out var address) || address.ToString() != text ||
                !(IPNetwork.Parse("10.0.0.0/8").Contains(address) ||
                  IPNetwork.Parse("100.64.0.0/10").Contains(address)))
                throw new InvalidOperationException();
            _approved.Add(address);
        }
    }

    public void Configure(IConfiguration settings)
    {
        settings["File:Locations:cos:Endpoint"] = "https://" + CosTarget.Domain;
        settings["File:Locations:cos:Region"] = "ap-shanghai";
        settings["File:Locations:cos:AddressingStyle"] = "VirtualHost";
        settings["File:Locations:cos:Bucket"] = Bucket;
        settings["File:AsyncUploadCompletion"] = "true";
        settings["File:Worker:Groups:UploadMerge"] = "1";
    }

    public bool Approved(IPAddress address) =>
        _approved.Contains(address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address);

    public async Task CheckDnsAsync()
    {
        var uri = new Uri("https://" + Host);
        var addresses = await Dns.GetHostAddressesAsync(Host);
        if (!HttpClient.DefaultProxy.IsBypassed(uri) || addresses.Length == 0 || !addresses.All(Approved))
            throw new InvalidOperationException();
    }
}
