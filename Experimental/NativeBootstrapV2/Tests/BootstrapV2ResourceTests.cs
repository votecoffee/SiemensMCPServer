using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using SiemensMCPServer.Mcp;
using Xunit;

[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public sealed class BootstrapV2ResourceTests
{
    private sealed class Driver : IResourceProcessDriver
    {
        internal readonly Dictionary<int, ResourceIdentity> Present = new();
        internal Driver() { Add(Process.GetCurrentProcess().Id, "100", @"c:\sanitized\owner.exe"); Add(100001, "200", @"c:\sanitized\worker.exe"); }
        internal void Add(int pid, string birth, string image) => Present[pid] = new ResourceIdentity { HostId = new string('f', 64), Pid = pid, Created = birth, Executable = image };
        public ResourceIdentity Capture(int pid) => Present[pid];
        public string State(ResourceIdentity actor) => Present.TryGetValue(actor.Pid, out var current) ? current.Same(actor) ? "alive" : "different" : "absent";
    }
    [Theory]
    [InlineData(false)][InlineData(true)]
    public void OwnDrainRequiresExistingTerminalReceiptAndPreservesPeersAndUncertainty(bool uncertain) {
        string root = Path.Combine(Environment.GetEnvironmentVariable("SIEMENS_MCP_DIAGNOSTIC_ROOT") ?? Path.GetTempPath(), "BootstrapResources-" + Guid.NewGuid().ToString("N"));
        var driver = new Driver(); var mine = new ResourceOwnership(root, driver); var peer = new ResourceOwnership(root, driver);
        string peerId = peer.Begin("retained peer"); string peerPath = Path.Combine(root, "resources", peerId + ".json"); byte[] peerBefore = File.ReadAllBytes(peerPath);
        Assert.True(mine.ConfirmOwnBootstrapDrain()); // Another generation is never retired here.
        string id = mine.Begin("own worker"); mine.Bind(id, 100001); Assert.False(mine.ConfirmOwnBootstrapDrain());
        string request = mine.BeginCleanup(id); Assert.False(mine.ConfirmOwnBootstrapDrain());
        if (!uncertain) driver.Present.Remove(100001);
        mine.CompleteCleanup(id, request, confirmedExited: false);
        string ownPath = Path.Combine(root, "resources", id + ".json"); byte[] ownBefore = File.ReadAllBytes(ownPath);
        Assert.Equal(!uncertain, mine.ConfirmOwnBootstrapDrain());
        Assert.Equal(peerBefore, File.ReadAllBytes(peerPath)); Assert.Equal(ownBefore, File.ReadAllBytes(ownPath));
    }

    [Theory]
    [InlineData("User-owned TIA may contain unsaved or uncertain engineering work. This is a report-only attachment; never terminate it.", true)]
    [InlineData("Native attachment teardown is uncertain.", false)]
    public void OwnDrainAcceptsOnlyTheStandingProtectionOnAReleasedAttachment(string barrier, bool expected)
    {
        string root = Path.Combine(Environment.GetEnvironmentVariable("SIEMENS_MCP_DIAGNOSTIC_ROOT") ?? Path.GetTempPath(), "BootstrapResources-" + Guid.NewGuid().ToString("N"));
        var driver = new Driver();
        const int tiaPid = 100002;
        driver.Add(tiaPid, "300", @"c:\sanitized\tia.exe");
        var mine = new ResourceOwnership(root, driver);
        string id = mine.Begin("user TIA", attached: true);
        mine.Bind(id, tiaPid);
        mine.Barrier(id, barrier);
        Assert.False(mine.ConfirmOwnBootstrapDrain());

        mine.ReleaseAttachment(id);
        string recordPath = Path.Combine(root, "resources", id + ".json");
        byte[] released = File.ReadAllBytes(recordPath);
        using var document = JsonDocument.Parse(released);
        Assert.Equal("released", document.RootElement.GetProperty("state").GetString());
        Assert.Equal(barrier, document.RootElement.GetProperty("recovery_barrier").GetString());
        Assert.Equal(expected, mine.ConfirmOwnBootstrapDrain());
        Assert.Equal(released, File.ReadAllBytes(recordPath));
        Assert.Equal("alive", driver.State(driver.Capture(tiaPid)));
    }
}
