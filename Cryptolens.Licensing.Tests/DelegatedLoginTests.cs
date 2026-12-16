using System.Buffers.Binary;
using System.Reflection;
using System.Security.Cryptography;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json;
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
