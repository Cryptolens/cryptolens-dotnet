using System.Buffers.Binary;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SKM.V3.Accounts;
using SKM.V3.Internal;

namespace Cryptolens.Licensing.Tests;

[TestClass]
[DoNotParallelize]
public sealed class DelegatedLoginTests
{
    [TestMethod]
    public void ExistingRsaClientVerifiesTheLegacyCollection()
    {
        using var key = RSA.Create(2048);
        var licenses = """[{"LicenseKey":{"Key":"test-license"}}]"""u8.ToArray();
        var devices = """["test-device"]"""u8.ToArray();
        var signDate = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var payload = new byte[licenses.Length + devices.Length + sizeof(long)];
        licenses.CopyTo(payload, 0);
        devices.CopyTo(payload, licenses.Length);
        BinaryPrimitives.WriteInt64LittleEndian(payload.AsSpan(licenses.Length + devices.Length), signDate);
        var signature = key.SignData(payload, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var response = JsonConvert.SerializeObject(new
        {
            result = 0,
            results = Convert.ToBase64String(licenses),
            activatedMachineCodes = Convert.ToBase64String(devices),
            signDate,
            signature = Convert.ToBase64String(signature)
        });

        Serve(response, () =>
        {
            var result = UserAccount.GetLicenseKeys("test-device", null, null, 0, key.ToXmlString(false), "existing");
            Assert.IsNull(result.Error);
            Assert.AreEqual("existing", result.LicenseKeyToken);
            Assert.AreEqual("test-license", result.Licenses.Single().Key);
        });
    }

#if NET10_0_OR_GREATER
#pragma warning disable SYSLIB5006
    [TestMethod]
    [DataRow("valid")]
    [DataRow("stale")]
    [DataRow("wrong-device")]
    [DataRow("wrong-format")]
    [DataRow("wrong-key-id")]
    [DataRow("wrong-publisher")]
    [DataRow("tampered")]
    [DataRow("invalid-identity")]
    public void MlDsaClientAuthenticatesTheCollectionBeforeReturningLicenses(string scenario)
    {
        if (!MLDsa.IsSupported) Assert.Inconclusive("The system cryptographic provider does not support ML-DSA.");
        using var key = MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa44);
        using var otherKey = MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa44);
        var publicKey = (scenario == "wrong-publisher" ? otherKey : key).ExportSubjectPublicKeyInfoPem();
        var keyId = Convert.ToHexString(SHA256.HashData(key.ExportSubjectPublicKeyInfo())).ToLowerInvariant();
        var now = DateTimeOffset.UtcNow;
        var claims = new JObject
        {
            ["format"] = scenario == "wrong-format" ? "MLDsaV1" : "MLDsaLicenseKeysV1",
            ["algorithm"] = "ML-DSA-44",
            ["keyId"] = scenario == "wrong-key-id" ? "wrong-id" : keyId,
            ["signDate"] = (scenario == "stale" ? now.AddMinutes(-6) : now).ToUnixTimeSeconds(),
            ["licenses"] = new JArray(new JObject
            {
                ["Key"] = "test-license",
                ["ProductId"] = scenario == "invalid-identity" ? 0 : 42
            }),
            ["activatedMachineCodes"] = new JArray(scenario == "wrong-device" ? "other-device" : "test-device")
        };
        var payload = Encoding.UTF8.GetBytes(claims.ToString(Formatting.None));
        var signature = key.SignData(payload);
        if (scenario == "tampered") payload[0] ^= 1;
        var response = JsonConvert.SerializeObject(new
        {
            result = 0,
            signedPayload = Convert.ToBase64String(payload),
            signature = Convert.ToBase64String(signature)
        });

        Serve(response, () =>
        {
            var result = UserAccount.GetLicenseKeysMlDsa("test-device", null, null, 0, publicKey, "existing");
            Assert.AreEqual("existing", result.LicenseKeyToken);
            if (scenario != "valid")
            {
                Assert.IsNotNull(result.Error);
                Assert.IsNull(result.Licenses);
                return;
            }

            Assert.IsNull(result.Error);
            Assert.AreEqual("test-license", (string?)result.Licenses.Single()["Key"]);
            Assert.IsNull(result.Licenses.Single()["MaxNoOfMachines"]);
        });
    }
#pragma warning restore SYSLIB5006
#endif

    private static void Serve(string response, Action test)
    {
        using var server = new LoopbackServer(200, "OK", response);
        var field = typeof(HelperMethods).GetField("SERVER", BindingFlags.Static | BindingFlags.NonPublic)!;
        var previous = field.GetValue(null);
        field.SetValue(null, server.BaseUrl + "/api/");
        try
        {
            test();
        }
        finally
        {
            field.SetValue(null, previous);
        }
    }
}
