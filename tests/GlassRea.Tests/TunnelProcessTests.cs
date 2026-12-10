using GlassRea.Core.Usage;

namespace GlassRea.Tests;

public class TunnelProcessTests
{
    private static bool Tunnel(string file, string stored = "") => TunnelProcesses.IsTunnel(@"C:\Tools\" + file, TunnelProcesses.Names(stored));

    [Theory]
    [InlineData("warp-svc.exe")]
    [InlineData("xray.exe")]
    [InlineData("sing-box.exe")]
    [InlineData("V2Ray.exe")]
    [InlineData("mihomo.exe")]
    [InlineData("mihomo-windows-amd64-v3.exe")]
    [InlineData("verge-mihomo-alpha.exe")]
    [InlineData("FlClashCore.exe")]
    public void KnownToolsAreMatchedOnEveryPc(string file) => Assert.True(Tunnel(file));

    [Theory]
    [InlineData("FlClash.exe")]
    [InlineData("clash-verge.exe")]
    [InlineData("mihomo-party.exe")]
    [InlineData("v2rayN.exe")]
    [InlineData("chrome.exe")]
    public void TheirAppsAreNot(string file) => Assert.False(Tunnel(file));

    [Fact]
    public void OwnEntriesMayUseAStar()
    {
        Assert.True(Tunnel("my-proxy-core-2.1.exe", "*proxy-core*"));
        Assert.True(Tunnel("MyVpn.exe", "myvpn.exe"));
        Assert.False(Tunnel("proxy.exe", "*proxy-core*"));
        Assert.False(Tunnel("a.b.exe", "a?b.exe")); // only * is special, and ? can't be in a file name
    }

    [Theory]
    [InlineData("*")]
    [InlineData("*.exe")]
    [InlineData("*a*")]
    [InlineData("*v2*")]
    [InlineData(@"C:\vpn\vpn.exe")]
    [InlineData("")]
    public void EntriesThatWouldTakeTooMuchAreRefused(string entry)
    {
        Assert.False(TunnelProcesses.Usable(entry));
        Assert.False(Tunnel("chrome.exe", entry));
        Assert.Empty(TunnelProcesses.Own(entry));
    }

    [Fact]
    public void TheSettingKeepsOnlyThePersonsOwn()
    {
        // Before 1.2.15 the setting held the known list too.
        var stored = "warp-svc.exe,wireguard.exe,openvpn.exe,ProtonVPN.WireGuardService.exe,nordvpn-service.exe,MyVpn.exe,myvpn.exe,*";
        Assert.Equal(["MyVpn.exe"], TunnelProcesses.Own(stored));
        Assert.True(Tunnel("openvpn.exe", "MyVpn.exe")); // a known one stays matched even when left out
    }

    [Fact]
    public void ClashToolsAreListedOnlyInAsia()
    {
        static string[] Listed(string? region) => [.. TunnelProcesses.Shown(region).Select(k => k.Name)];
        Assert.Contains("FlClash", Listed("CN"));
        Assert.Contains("FlClash", Listed("IR"));
        Assert.DoesNotContain("FlClash", Listed("US"));
        Assert.DoesNotContain("FlClash", Listed("RU"));
        Assert.DoesNotContain("FlClash", Listed(null));
        Assert.Contains("Xray", Listed("US")); // known worldwide
        Assert.Contains("Cloudflare WARP", Listed("DE"));
    }
}
