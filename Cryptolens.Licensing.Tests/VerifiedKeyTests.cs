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
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void RsaMetadataChecksEverySignedValueIncludingRestrictedStatus(bool includeStatus)
    {
        using var signer = RSA.Create(2048);
        var publicKey = signer.ToXmlString(false);
        var metadata = new KeyMetadata
        {
            ActivatedMachines = 3,
            UsedFloatingMachines = 1,
            LicenseStatus = includeStatus ? new LicenseStatus { IsValid = true } : null
        };
        var data = JsonSerializer.SerializeToUtf8Bytes(metadata);
        metadata.Signature = Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(new
        {
            Version = 1,
            Data = Convert.ToBase64String(data),
            Signature = Convert.ToBase64String(signer.SignData(data, HashAlgorithmName.SHA512, RSASignaturePadding.Pkcs1))
        }));

        Assert.IsTrue(metadata.VerifySignature(publicKey));
        metadata.UsedFloatingMachines++;
        Assert.IsFalse(metadata.VerifySignature(publicKey));
        metadata.UsedFloatingMachines--;
        metadata.ActivatedMachines++;
        Assert.IsFalse(metadata.VerifySignature(publicKey));
        metadata.ActivatedMachines--;
        metadata.LicenseStatus = includeStatus ? null : new LicenseStatus();
        Assert.IsFalse(metadata.VerifySignature(publicKey));
        metadata.Signature = "invalid";
        Assert.IsFalse(metadata.VerifySignature(publicKey));
    }

#if NET10_0_OR_GREATER
    private const int ProductId = 42;
    private const string LicenseCode = "fixture-license";
    private const string Token = "fixture-token";

    private static Dictionary<string, object?> Claims() => new()
    {
        ["ProductId"] = ProductId,
        ["Key"] = LicenseCode,
        ["ID"] = 7,
        ["GlobalId"] = 9001L,
        ["Expires"] = 2000000000,
        ["Block"] = false,
        ["MaxNoOfMachines"] = 5,
        ["Reseller"] = new { Id = 123, Name = "Example reseller", Created = 1700000000 },
        ["ActivatedMachines"] = new object?[]
        {
            null, // Old restricted floating responses could include a placeholder.
            new { Mid = "floating:fixture-device", Time = 1700000000, FriendlyName = "TestDevice", FloatingExpires = 1700000120 }
        }
    };

    [TestMethod]
    public void RsaOverloadsAndConfiguredClientVerifySignedResponses()
    {
        using var signer = RSA.Create(2048);
        var publicKey = signer.ToXmlString(false);
        var payload = JsonSerializer.SerializeToUtf8Bytes(Claims());
        var envelope = JsonSerializer.Serialize(new
        {
            result = 0,
            licenseKey = Convert.ToBase64String(payload),
            signature = Convert.ToBase64String(signer.SignData(payload, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
        });

        VerifyModelRequests(publicKey, envelope, mlDsa: false);
    }

    [TestMethod]
    [DataRow(false, 5)]
    [DataRow(true, 0)]
    [DataRow(false, -1)]
    public void MlDsaOverloadsAndConfiguredClientVerifySignedResponses(bool usePem, int expectedLimit)
    {
        var claims = Claims();
        if (expectedLimit == -1)
            claims.Remove("MaxNoOfMachines");
        else
            claims["MaxNoOfMachines"] = expectedLimit;

        var (publicKey, envelope) = SignMlDsa(claims, usePem);
        VerifyModelRequests(publicKey, envelope, mlDsa: true, expectedLimit);
    }

    [TestMethod]
    [DataRow("5")]
    [DataRow(-1)]
    [DataRow(null)]
    public void MlDsaRejectsMalformedMachineLimits(object? value)
    {
        var claims = Claims();
        claims["MaxNoOfMachines"] = value;
        var (publicKey, envelope) = SignMlDsa(claims, false);

        Assert.IsNull(new LicenseKey().LoadFromString(publicKey, envelope));
    }

    private static (string PublicKey, string Envelope) SignMlDsa(object claims, bool usePem)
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
            license = claims,
            metadata = new { ActivatedMachines = 3 }
        });
        var envelope = JsonSerializer.Serialize(new
        {
            result = 0,
            signedPayload = Convert.ToBase64String(payload),
            signature = Convert.ToBase64String(signer.SignData(payload)),
            metadata = new { ActivatedMachines = 9 }
        });

        return (publicKey, envelope);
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

    private static void VerifyModelRequests(string publicKey, string envelope, bool mlDsa, int expectedLimit = 5)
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
        AssertVerified(activated, publicKey, mlDsa, expectedLimit);
        if (expectedLimit < 0)
            Assert.Throws<ArgumentException>(() => Helpers.GetFloatingLicenseInformation(activation, activated));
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
        AssertVerified(current, publicKey, mlDsa, expectedLimit);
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

    private static void AssertVerified(KeyInfoResult result, string publicKey, bool mlDsa, int expectedLimit)
    {
        Assert.AreEqual(ResultType.Success, result.Result, result.Message);
        Assert.AreEqual(ProductId, result.LicenseKey.ProductId);
        Assert.AreEqual(LicenseCode, result.LicenseKey.Key);
        var loaded = new LicenseKey().LoadFromString(publicKey, result.LicenseKey.SaveAsString());
        Assert.IsNotNull(loaded);
        Assert.AreEqual(LicenseCode, loaded.Key);
        Assert.AreEqual(expectedLimit, result.LicenseKey.MaxNoOfMachines);
        Assert.AreEqual(expectedLimit, loaded.MaxNoOfMachines);
        Assert.AreEqual("TestDevice", loaded.ActivatedMachines.Single().FriendlyName);
        Assert.AreEqual(DateTimeOffset.FromUnixTimeSeconds(1700000120).UtcDateTime, loaded.ActivatedMachines.Single().FloatingExpires);
        Assert.AreEqual("Example reseller", loaded.Reseller.Name);
        Assert.IsNotNull(loaded.HasValidSignature(publicKey));

        void RejectChange(Action<LicenseKey> change)
        {
            var copy = LicenseKey.FromResponse(publicKey, loaded.RawResponse);
            change(copy);
            Assert.IsNull(copy.HasValidSignature(publicKey));
        }

        RejectChange(key => key.ID++);
        RejectChange(key => key.GlobalId++);
        RejectChange(key => key.Reseller.Name = "changed");
        RejectChange(key => key.ActivatedMachines[0].FriendlyName = "changed");
        RejectChange(key => key.ActivatedMachines[0].FloatingExpires = DateTime.MaxValue);
        RejectChange(key => key.MaxNoOfMachines++);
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
#endif
}
