#if NET10_0_OR_GREATER
using System.Security.Cryptography;
using System.Text.Json;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using SKM.V3;
using SKM.V3.Methods;
using SKM.V3.Models;

namespace Cryptolens.Licensing.Tests;

[TestClass]
[DoNotParallelize]
public sealed class VerifiedKeyTests
{
    private const int ProductId = 42;
    private const string LicenseCode = "fixture-license";
    private const string Token = "fixture-token";

    private static readonly object Claims = new
    {
        ProductId,
        Key = LicenseCode,
        Expires = 2000000000,
        Block = false,
        MaxNoOfMachines = 5
    };

    [TestMethod]
    public void RsaOverloadsAndConfiguredClientVerifySignedResponses()
    {
        using var signer = RSA.Create(2048);
        var publicKey = signer.ToXmlString(false);
        var payload = JsonSerializer.SerializeToUtf8Bytes(Claims);
        var envelope = JsonSerializer.Serialize(new
        {
            result = 0,
            licenseKey = Convert.ToBase64String(payload),
            signature = Convert.ToBase64String(signer.SignData(payload, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
        });

        VerifyModelRequests(publicKey, envelope, mlDsa: false);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void MlDsaOverloadsAndConfiguredClientVerifySignedResponses(bool usePem)
    {
        if (!MLDsa.IsSupported)
            Assert.Inconclusive("The platform provider does not support ML-DSA.");

#pragma warning disable SYSLIB5006
        using var signer = MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa44);
        var publicDer = signer.ExportSubjectPublicKeyInfo();
        var publicKey = usePem ? signer.ExportSubjectPublicKeyInfoPem() : Convert.ToBase64String(publicDer);
#pragma warning restore SYSLIB5006
        var payload = JsonSerializer.SerializeToUtf8Bytes(new
        {
            format = "MLDsaV1",
            algorithm = "ML-DSA-44",
            keyId = Convert.ToHexString(SHA256.HashData(publicDer)).ToLowerInvariant(),
            license = Claims,
            metadata = new { ActivatedMachines = 3 }
        });
        var envelope = JsonSerializer.Serialize(new
        {
            result = 0,
            signedPayload = Convert.ToBase64String(payload),
            signature = Convert.ToBase64String(signer.SignData(payload)),
            metadata = new { ActivatedMachines = 9 }
        });

        VerifyModelRequests(publicKey, envelope, mlDsa: true);
    }

    [TestMethod]
    [DataRow("<NotAnRsaKey/>")]
    [DataRow("invalid-ml-dsa")]
    public void InvalidPublicKeysSendNoRequests(string publicKey)
    {
        using var server = new LoopbackServer(200, "OK", "{}");
        var activate = Key.Activate(Token, new ActivateModel { LicenseServerUrl = server.BaseUrl, OSInfo = "" }, publicKey);
        var getKey = Key.GetKey(Token, new KeyInfoModel { LicenseServerUrl = server.BaseUrl }, publicKey);

        Assert.AreEqual(ResultType.Error, activate.Result);
        Assert.AreEqual(ResultType.Error, getKey.Result);
        Assert.IsNull(server.Request);
    }

    [TestMethod]
    public void LegacyModelBasedRsaCallsStillReturnTheLegacyResult()
    {
        var envelope = JsonSerializer.Serialize(new { result = 0, licenseKey = new { ProductId, Key = LicenseCode } });
        using var activationServer = new LoopbackServer(200, "OK", envelope);
        var activated = Key.Activate(Token, new ActivateModel
        {
            ProductId = ProductId,
            Key = LicenseCode,
            Sign = true,
            OSInfo = "",
            LicenseServerUrl = activationServer.BaseUrl
        });
        Assert.AreEqual(LicenseCode, activated.LicenseKey.Key);

        using var getServer = new LoopbackServer(200, "OK", envelope);
        var current = Key.GetKey(Token, new KeyInfoModel
        {
            ProductId = ProductId,
            Key = LicenseCode,
            Sign = true,
            LicenseServerUrl = getServer.BaseUrl
        });
        Assert.AreEqual(LicenseCode, current.LicenseKey.Key);
        StringAssert.Contains(getServer.Request!, "SignMethod=LinqSign");
        Assert.IsFalse(getServer.Request!.Contains("LicenseFormat=", StringComparison.Ordinal));
    }

    private static void VerifyModelRequests(string publicKey, string envelope, bool mlDsa)
    {
        using var activationServer = new LoopbackServer(200, "OK", envelope);
        var activation = new ActivateModel
        {
            ProductId = ProductId,
            Key = LicenseCode,
            MachineCode = "fixture-device",
            FloatingTimeInterval = 120,
            MaxOverdraft = 2,
            FriendlyName = "TestDevice",
            FieldsToReturn = 7,
            Metadata = true,
            OSInfo = "",
            LicenseServerUrl = activationServer.BaseUrl + "/"
        };
        var activated = Key.Activate(Token, activation, publicKey);
        AssertVerified(activated, publicKey, mlDsa);
        Assert.IsFalse(activation.Sign);
        Assert.AreEqual("", activation.OSInfo);
        AssertRequest(activationServer, "activate", mlDsa);
        StringAssert.Contains(activationServer.Request!, "MachineCode=fixture-device");
        StringAssert.Contains(activationServer.Request!, "FloatingTimeInterval=120");
        StringAssert.Contains(activationServer.Request!, "MaxOverdraft=2");
        StringAssert.Contains(activationServer.Request!, "FriendlyName=TestDevice");
        StringAssert.Contains(activationServer.Request!, "FieldsToReturn=7");

        using var getServer = new LoopbackServer(200, "OK", envelope);
        var current = Key.GetKey(Token, new KeyInfoModel
        {
            ProductId = ProductId,
            Key = LicenseCode,
            FieldsToReturn = 7,
            Metadata = true,
            LicenseServerUrl = getServer.BaseUrl
        }, publicKey);
        AssertVerified(current, publicKey, mlDsa);
        AssertRequest(getServer, "getkey", mlDsa);
        Assert.IsFalse(getServer.Request!.Contains("MachineCode=", StringComparison.Ordinal));

        using var mismatchServer = new LoopbackServer(200, "OK", envelope);
        var mismatch = Key.GetKey(Token, new KeyInfoModel
        {
            ProductId = ProductId + 1,
            Key = LicenseCode,
            LicenseServerUrl = mismatchServer.BaseUrl
        }, publicKey);
        Assert.AreEqual(ResultType.Error, mismatch.Result);
        Assert.IsNull(mismatch.LicenseKey);

        using var configuredActivateServer = new LoopbackServer(200, "OK", envelope);
        var configuredActivate = new ConfiguredKey(publicKey, serverUrl: configuredActivateServer.BaseUrl);
        Assert.AreEqual(LicenseCode, (string?)configuredActivate.Activate(Token, ProductId, LicenseCode, "fixture-device")["Key"]);

        using var configuredGetServer = new LoopbackServer(200, "OK", envelope);
        var configuredGetKey = new ConfiguredKey(publicKey, serverUrl: configuredGetServer.BaseUrl);
        Assert.AreEqual(LicenseCode, (string?)configuredGetKey.GetKey(Token, ProductId, LicenseCode)["Key"]);
    }

    private static void AssertVerified(KeyInfoResult result, string publicKey, bool mlDsa)
    {
        Assert.AreEqual(ResultType.Success, result.Result, result.Message);
        Assert.AreEqual(ProductId, result.LicenseKey.ProductId);
        Assert.AreEqual(LicenseCode, result.LicenseKey.Key);
        var loaded = new LicenseKey().LoadFromString(publicKey, result.LicenseKey.SaveAsString());
        Assert.IsNotNull(loaded);
        Assert.AreEqual(LicenseCode, loaded.Key);
        if (mlDsa)
            Assert.AreEqual(3, result.Metadata.ActivatedMachines);
    }

    private static void AssertRequest(LoopbackServer server, string operation, bool mlDsa)
    {
        Assert.IsNotNull(server.Request);
        StringAssert.StartsWith(server.Request, $"POST /api/key/{operation}/ ");
        StringAssert.Contains(server.Request, "Sign=True");
        StringAssert.Contains(server.Request, "SignMethod=StringSign");
        StringAssert.Contains(server.Request, "Metadata=True");
        Assert.AreEqual(mlDsa, server.Request.Contains("LicenseFormat=MLDsaV1", StringComparison.Ordinal));
    }
}
#endif
