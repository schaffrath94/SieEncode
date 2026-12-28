// Compiled only for the explicit, software-only test of the pinned x64 bundle.
using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using Xunit;

namespace RFiDGear.Tests;

public sealed partial class SieEncodeOriginalTests
{
    [Fact]
    public void PublishedAssembliesMatchReviewed230Package()
    {
        // Resolve in the testhost's default load context. A successful source
        // rebuild or a matching version number cannot substitute for these bytes.
        static void Check(string name, string expected)
        {
            var loaded = Assembly.Load(new AssemblyName(name));
            Assert.Equal(name, loaded.GetName().Name);
            Assert.Equal(Path.GetDirectoryName(typeof(SieEncodeOriginalTests).Assembly.Location),
                Path.GetDirectoryName(loaded.Location));
            using var input = File.OpenRead(loaded.Location);
            Assert.Equal(expected, Convert.ToHexString(SHA256.HashData(input)));
        }
        Check("RFiDGear", "384ADEB666395A0F61897E67BE4D43064B79ACC1E7A328CADD3CA78B32F774DE");
        Check("RFiDGear.Bridge.Contracts", "B77DE8C75156B24DA205AE3CB6D118C89D21D835777468AE16619D71DC0940E3");
        Check("RFiDGear.Contracts", "05A3759AC243FFF078D555BF428324D8D56E8E579A5FE827B70D46F12AC798A7");
        Check("RFiDGear.ExtensionSdk", "5DF9B3929CB6E43F69A1DEDEA50D3766093CDA4989526D42EA2B9CBC7766721A");
    }
}
