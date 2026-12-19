using System;
using RDP_Portal;
using Xunit;

namespace RdpPortal.Tests
{
    public class RdpFileTests
    {
        private static readonly string[] RemovePrefixes =
        {
            "full address:",
            "password",
            "winposstr",
            "desktopwidth:"
        };

        [Fact]
        public void Merge_KeepsUnknownKeysAndAppendsGeneratedLines()
        {
            var existing = new[]
            {
                "gatewayhostname:s:gw.corp.local",
                "full address:s:old-host",
                "desktopwidth:i:800",
                "audiomode:i:0"
            };

            var generated = new[]
            {
                "full address:s:new-host",
                "desktopwidth:i:1920"
            };

            var result = RdpFile.Merge(existing, generated, RemovePrefixes);

            Assert.Equal(new[]
            {
                "gatewayhostname:s:gw.corp.local",
                "audiomode:i:0",
                "full address:s:new-host",
                "desktopwidth:i:1920"
            }, result);
        }

        [Fact]
        public void Merge_EmptyExisting_ReturnsGeneratedOnly()
        {
            var result = RdpFile.Merge(
                Array.Empty<string>(),
                new[] { "full address:s:host", "audiomode:i:0" },
                RemovePrefixes);

            Assert.Equal(new[] { "full address:s:host", "audiomode:i:0" }, result);
        }

        [Fact]
        public void Merge_ReplacesEveryPasswordPrefixedLine()
        {
            var existing = new[]
            {
                "gatewayhostname:s:gw.corp.local",
                "password 51:b:OLD1",
                "password 51:b:OLD2",
                "promptcredentialonce:i:0"
            };

            var result = RdpFile.Merge(existing, new[] { "password 51:b:NEW" }, RemovePrefixes);

            Assert.Equal(new[]
            {
                "gatewayhostname:s:gw.corp.local",
                "promptcredentialonce:i:0",
                "password 51:b:NEW"
            }, result);
        }

        [Fact]
        public void Merge_WithoutPrefixes_KeepsAllExistingLines()
        {
            var existing = new[] { "a:i:1", "b:s:2" };

            var result = RdpFile.Merge(existing, new[] { "c:i:3" }, Array.Empty<string>());

            Assert.Equal(new[] { "a:i:1", "b:s:2", "c:i:3" }, result);
        }
    }
}
