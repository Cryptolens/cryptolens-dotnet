#if NET10_0_OR_GREATER
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SKM.V3.Internal;
using SKM.V3.Methods;

namespace Cryptolens.Licensing.Tests;

[TestClass]
[DoNotParallelize]
public sealed class MlDsaActivationTests
{
    [TestMethod]
    [TestCategory("Live")]
    public void ActivateVerifiesHostedMlDsaResponse()
    {
        // Use the same license and machine as TestKey.SignatureTest.
        const int productId = 3349;
        const string licenseKey = "MTMPW-VZERP-JZVNZ-SCPZM";
        const string machineCode = "test";
        string token = GetActivationToken();

        var client = new ConfiguredKey(PublisherPublicKey, LicenseSignatureAlgorithm.MlDsa44, GetApiUrl());
        var license = client.Activate(token, productId, licenseKey, machineCode);

        Assert.AreEqual(productId, (int?)license["ProductId"]);
        Assert.IsTrue(string.Equals(licenseKey, (string?)license["Key"], StringComparison.OrdinalIgnoreCase),
            "The verified response belongs to a different license.");
    }

    private static string GetActivationToken([CallerFilePath] string sourceFile = "")
    {
        // Read the local resource without embedding the other tokens in the .NET 10 test assembly.
        string path = Path.Combine(Path.GetDirectoryName(sourceFile)!, "..", "SKM Test", "AccessToken.resx");
        if (!File.Exists(path))
        {
            Assert.Inconclusive("The local SKM Test/AccessToken.resx file is missing.");
        }

        string? token = XDocument.Load(path).Root?.Elements("data")
            .SingleOrDefault(item => (string?)item.Attribute("name") == "Activate")
            ?.Element("value")?.Value;

        if (string.IsNullOrWhiteSpace(token))
        {
            Assert.Inconclusive("The Activate resource is missing or empty in SKM Test/AccessToken.resx.");
        }

        return token.Trim();
    }

    private static string GetApiUrl()
    {
        // ConfiguredKey defaults to production even when Key.Activate uses a development server.
        var field = typeof(HelperMethods).GetField("DOMAIN", BindingFlags.Static | BindingFlags.NonPublic);
        string? url = field?.GetValue(null) as string;

        Assert.IsTrue(Uri.TryCreate(url, UriKind.Absolute, out var endpoint) &&
            (endpoint.Scheme == Uri.UriSchemeHttps || endpoint.IsLoopback),
            "Expected an HTTPS or local API endpoint in HelperMethods.DOMAIN.");

        return endpoint.AbsoluteUri;
    }

    private const string PublisherPublicKey = "MIIFMjALBglghkgBZQMEAxEDggUhAE433e0bMuChpvlj8zbc4rc6sS3kc19Brmcrd3Z/+/6Naer7yqE/fc6zXOe8/1MlVFQyqI66L5qPdBZPZ9E0Lg70uTI3mvK33EpRgg53n6qhgwWAtLxayzI+AnksM77fbEBs6NFW8tbSGAL8fC5DeYO/6sO5A78Rr6Mh9HMO6k1AiimLOHyJNSBWY0o5lQOE5g/Exaame8S8Zt3aj7PMLJjODX1peitWDoDcGdwyGnFJXqgSUc7X7XK9Tu0w5lOBDCCNttZhdeYtHAQp7DjgYkd4OVRVelrIT68bD2Z/Rt9xFxcIZGFmvBgNMoEpIfIwwWq3G4eCyHTROCrsy1f6TebC8oY5u4zFKhG1ElPh1VKxXrt+EFiwMDWHuMQDibMvFsjyjnFnw5nd33VV5mBKfja+ywOECncOK0hIHTzeJt4mgJ9vkzONgJPxyAxq9btfT2EzXh+QdsIEPQOEdgavS8prOZnBhSRpgeorbzXsahtrsf8qtORwv6NxeC7SJR4duut7bWg2uZkeRsy8xluL08UsO6GCZdi8Fm7F6aI7ArSh/xxp6IQymGy/tlP5qgXdIEFHlyeT1VNj8QBwlGbHD7xPnIY29PEOvwQFE5fhskFeAWwpig0BbL+Kwk4ua6I571CuEre2ghNdHUfRACSB6N+9TYPbzZifusmfMYZpm7jDMVJuJv2EkqlSYKFQvBhxJKDQQH4pIlQlQfA3z6WMu9qmIbj2WPz4pMJiBbGd39rumnrZ0nxbT3BciXtbPnGItwgMmMgjZjg9Rr5qz5Qqnp8oFZlKCv7ltkP4kx6roiqrbERDreBY/n9ZyO0La+X9305UKysdt7YbrHjxRHLbCMU5n/hXrw45KH7Uxwo698+6rmp/TfmC9nA5f3vgYsmDGA1F2U0VNqgPSphcoTALrIOSy8Vts3FU1tO9qrLUoB+CFahEKu4ACjRx+lAvwhZYt05+saLdRR0UWVxYtCkGteFwRa94D5ddnugRI93I9Pr0Zdlh/rtXWKkLWFx38RHc/SU6fkEBJkITy02tkZVhRiENrZ2jEXYzTEEQZKemUh1yY1hYAh2zHU9A6A0qDOG4YJF0vUp0e0cMVMeN+OYYogDcvYFFPL9EU39CO+w//QMuSvcBa+QSL8KoNcTB0vcd3WwKVvHpFpPAHJoN3bgkrL7yp8FItQSyoFsrhEW7tnGvNgMdolfbrvPKOUuvXUnv7VFPKpg8jPR14CaUmGG7KEkId3GDYJgKNqXslCXJU+xTg24DTlsArgn+XJekuWZcnDsLIodsHQ4WZo3FZ6dQh1pHUG6K2Yi8GgqVHMBNlSLZ10dpWKY6JUgji+YiQIjY3FZxeCrOXyE7VJd/6GZOUTxmv2Ygs/uXhDVJUDrHHWS+0F9EuoJ5/9jhUuoHEGmgTp4Usxt9OmP2YmVUvbmL7Sf2iNd/0uU5x/3xj360jy6/k5E9IPXCJDs6wteZ9VVlDqxFp8b8J9VQe2xtlq7RTqt8EPRm1Z9BMswdF1UeNolDje5FMn2s4ZfrSFFoNfXfu1/CTcGGMAbQuMNSgzpie/0c4PZNPgB08K1u4JcPohSlzpfQNce0IaBWFydnD7OJYoK0GSgKS2NIy/XC3XB2tDXM6o1H1+afZ45gCX9Xo3YfMG1A7En/7UR0fYAANlHXsiAwM90jQJHPDlijsNSJZWBy4mculuGhJjJG8M+IFhRpHhGM9YBOdOfuFfHlZPvGIaSzJ0gHXfKt4HIfjMh/WEw=";
}
#endif
