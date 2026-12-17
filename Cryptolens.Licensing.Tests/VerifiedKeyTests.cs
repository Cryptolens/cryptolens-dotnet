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
        SignMetadata(signer, metadata);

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

    private static void SignMetadata(RSA signer, KeyMetadata metadata)
    {
        var data = JsonSerializer.SerializeToUtf8Bytes(metadata);
        metadata.Signature = Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(new
        {
            Version = 1,
            Data = Convert.ToBase64String(data),
            Signature = Convert.ToBase64String(signer.SignData(data, HashAlgorithmName.SHA512, RSASignaturePadding.Pkcs1))
        }));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("not-base64")]
    [DataRow("AA==")]
    public void DamagedRsaResponsesFailVerificationWithoutThrowing(string? damaged)
    {
        using var signer = RSA.Create(2048);
        var publicKey = signer.ToXmlString(false);
        var payload = JsonSerializer.SerializeToUtf8Bytes(new { ProductId = 42, Key = "example" });
        var response = new RawResponse
        {
            Result = ResultType.Success,
            LicenseKey = Convert.ToBase64String(payload),
            Signature = Convert.ToBase64String(signer.SignData(payload, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
        };
        var license = LicenseKey.FromResponse(publicKey, response);
        Assert.IsNotNull(license);
        Assert.IsNotNull(license.HasValidSignature(publicKey));

        var signature = response.Signature;
        response.Signature = damaged;
        Assert.IsNull(license.HasValidSignature(publicKey));
        Assert.IsNull(LicenseKey.FromResponse(publicKey, response));

        response.Signature = signature;
        response.LicenseKey = damaged;
        Assert.IsNull(license.HasValidSignature(publicKey));
        Assert.IsNull(LicenseKey.FromResponse(publicKey, response));
    }

    [TestMethod]
    [DataRow(-1, 0)]
    [DataRow(0, 0)]
    [DataRow(0, 2)]
    [DataRow(5, -1)]
    public void UnknownAvailabilityDoesNotProduceFloatingLicenseInformation(int limit, int used)
    {
        var request = new ActivateModel();
        var result = new KeyInfoResult
        {
            Result = ResultType.Success,
            LicenseKey = new LicenseKey { MaxNoOfMachines = limit },
            Metadata = new KeyMetadata { UsedFloatingMachines = used }
        };

        Assert.IsFalse(Helpers.TryGetFloatingLicenseInformation(request, result, out var fromResult));
        Assert.IsNull(fromResult);
        Assert.IsFalse(Helpers.TryGetFloatingLicenseInformation(0, limit, used, out var fromCounts));
        Assert.IsNull(fromCounts);
        Assert.Throws<ArgumentException>(() => Helpers.GetFloatingLicenseInformation(request, result));
        Assert.Throws<ArgumentException>(() => Helpers.GetFloatingLicenseInformation(0, limit, used));
    }

    [TestMethod]
    public void TryGetFloatingLicenseInformationRequiresBothCountsAndPreservesOverdraft()
    {
        var request = new ActivateModel { MaxOverdraft = 2 };
        var result = new KeyInfoResult { Result = ResultType.Success, LicenseKey = new LicenseKey { MaxNoOfMachines = 5 } };
        Assert.IsFalse(Helpers.TryGetFloatingLicenseInformation(request, result, out var information));
        Assert.IsNull(information);

        result.Metadata = new KeyMetadata { UsedFloatingMachines = 0 };
        Assert.IsTrue(Helpers.TryGetFloatingLicenseInformation(request, result, out information));
        Assert.AreEqual(7, information.AvailableDevices);
        Assert.AreEqual(0, information.OverdraftDevices);

        result.Metadata.UsedFloatingMachines = 6;
        Assert.IsTrue(Helpers.TryGetFloatingLicenseInformation(request, result, out information));
        Assert.AreEqual(1, information.AvailableDevices);
        Assert.AreEqual(6, information.UsedDevices);
        Assert.AreEqual(1, information.OverdraftDevices);
        Assert.AreEqual(information.AvailableDevices, Helpers.GetFloatingLicenseInformation(request, result).AvailableDevices);

        result.Result = ResultType.Error;
        Assert.IsFalse(Helpers.TryGetFloatingLicenseInformation(request, result, out information));
        Assert.IsNull(information);
    }

    private const int ProductId = 42;
    private const string LicenseCode = "fixture-license";
    private const string MixedCaseCode = "FiXtUrE-LiCeNsE";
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

    // Keep requests in this process even when testing a missing server override.
    private static void WithDefaultServer(LoopbackServer server, Action test)
    {
        var field = typeof(SKM.V3.Internal.HelperMethods).GetField("SERVER",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
        var previous = field.GetValue(null);
        field.SetValue(null, server.BaseUrl + "/api/");
        try { test(); }
        finally { field.SetValue(null, previous); }
    }

    [TestMethod]
    [DataRow(false, null)]
    [DataRow(false, "")]
    [DataRow(true, null)]
    [DataRow(true, "")]
    public void RsaRefreshUsesDefaultServerForNullOrEmptyUrl(bool activate, string? serverUrl)
    {
        using var signer = RSA.Create(2048);
        var publicKey = signer.ToXmlString(false);
        var claims = Claims();
        var original = SignRsaClaims(signer, claims, null);
        claims["F1"] = true;
        using var server = new LoopbackServer(200, "OK", original, SignRsaClaims(signer, claims, null));

        WithDefaultServer(server, () =>
        {
            var response = activate
                ? Key.Activate(Token, ProductId, LicenseCode, "fixture-device", OSInfo: "", LicenseServerUrl: serverUrl)
                : Key.GetKey(Token, ProductId, LicenseCode, LicenseServerUrl: serverUrl);
            var license = LicenseKey.FromResponse(publicKey, response);
            Assert.IsNotNull(license);
            Assert.IsFalse(license.F1);

            Assert.IsTrue(license.Refresh(Token));
            StringAssert.StartsWith(server.Request!, "POST /api/key/getkey/ ");
            Assert.IsTrue(license.F1);
            Assert.IsNotNull(license.HasValidSignature(publicKey));
        });
    }

    [TestMethod]
    public void RsaRefreshReplacesTheSignedResponse()
    {
        using var signer = RSA.Create(2048);
        CheckVerifiedRefresh(signer.ToXmlString(false), claims => SignRsaClaims(signer, claims, null), false);
    }

#if NET10_0_OR_GREATER
    [TestMethod]
    public void MlDsaRefreshReplacesTheSignedResponse()
    {
        if (!MLDsa.IsSupported)
            Assert.Inconclusive("The platform provider does not support ML-DSA.");

#pragma warning disable SYSLIB5006
        using var signer = MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa44);
        var publicKey = Convert.ToBase64String(signer.ExportSubjectPublicKeyInfo());
#pragma warning restore SYSLIB5006
        CheckVerifiedRefresh(publicKey, claims => SignMlDsa(signer, claims, false).Envelope, true);
    }
#endif

    private static void CheckVerifiedRefresh(string publicKey, Func<object, string> sign, bool mlDsa)
    {
        var claims = Claims();
        var original = sign(claims);
        claims["Key"] = MixedCaseCode;
        claims["F1"] = true;
        claims["Reseller"] = new { Id = 987, Name = "Updated reseller" };
        var updated = sign(claims);
        var invalid = JsonSerializer.Deserialize<Dictionary<string, object>>(updated)!;
        invalid["signature"] = "AA==";
        var invalidSignature = JsonSerializer.Serialize(invalid);
        claims["ProductId"] = ProductId + 1;
        var wrongProduct = sign(claims);
        claims["ProductId"] = ProductId;
        claims["Key"] = "another-license";
        var wrongLicense = sign(claims);

        using var fallback = new LoopbackServer(200, "OK", "{\"result\":1}");
        using var server = new LoopbackServer(200, "OK", original, updated, wrongProduct, wrongLicense, invalidSignature,
            "{\"result\":0,\"licenseKey\":{\"F1\":false}}", "{\"result\":1}");
        WithDefaultServer(fallback, () =>
        {
            var request = new ActivateModel
            {
                ProductId = ProductId, Key = LicenseCode, FieldsToReturn = 7,
                OSInfo = "", LicenseServerUrl = server.BaseUrl
            };
            var license = Key.Activate(Token, request, publicKey).LicenseKey;
            request.LicenseServerUrl = fallback.BaseUrl;
            request.FieldsToReturn = 0;
            Assert.IsNotNull(license);
            Assert.IsFalse(license.F1);
            Assert.IsTrue(license.Refresh(Token));
            StringAssert.StartsWith(server.Request!, "POST /api/key/getkey/ ");
            StringAssert.Contains(server.Request!, "Sign=True");
            StringAssert.Contains(server.Request!, "SignMethod=StringSign");
            Assert.AreEqual(mlDsa, server.Request!.Contains("LicenseFormat=MLDsaV1", StringComparison.Ordinal));
            StringAssert.Contains(server.Request!, "FieldsToReturn=7");
            Assert.AreEqual(MixedCaseCode, license.Key);
            Assert.IsTrue(license.F1);
            Assert.AreEqual("Updated reseller", license.Reseller.Name);
            Assert.IsNotNull(license.HasValidSignature(publicKey));

            var saved = license.SaveAsString();
            Assert.IsFalse(saved.Contains(server.BaseUrl, StringComparison.Ordinal));
            Assert.IsFalse(saved.Contains(Token, StringComparison.Ordinal));
            var loaded = new LicenseKey().LoadFromString(publicKey, saved);
            Assert.IsNotNull(loaded);
            Assert.IsTrue(loaded.F1);
            Assert.IsNotNull(loaded.HasValidSignature(publicKey));

            Assert.IsFalse(license.Refresh(Token, true));   // Different product
            Assert.IsFalse(license.Refresh(Token, false));  // Different license
            Assert.IsFalse(license.Refresh(Token));         // Invalid signature
            Assert.IsFalse(license.Refresh(Token));         // Unsigned response
            Assert.IsFalse(license.Refresh(Token));         // Server error
            Assert.AreEqual(saved, license.SaveAsString());
            Assert.IsTrue(license.F1);
            Assert.IsNotNull(license.HasValidSignature(publicKey));
            Assert.IsNull(fallback.Request);
        });

        using var hosted = new LoopbackServer(200, "OK", updated);
        WithDefaultServer(hosted, () =>
        {
            var file = JsonSerializer.Deserialize<Dictionary<string, object>>(original)!;
            file["RequestServerUrl"] = fallback.BaseUrl;
            file["RequestFieldsToReturn"] = 42;
            var loaded = new LicenseKey().LoadFromString(publicKey, JsonSerializer.Serialize(file));
            Assert.IsNotNull(loaded);
            Assert.IsTrue(loaded.Refresh(Token, false));
            Assert.IsTrue(loaded.F1);
            Assert.IsNotNull(loaded.HasValidSignature(publicKey));
            StringAssert.Contains(hosted.Request!, "Sign=True");
            StringAssert.Contains(hosted.Request!, "FieldsToReturn=0");
        });
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void LegacyRefreshPreservesTheSignOption(bool sign)
    {
        var envelope = JsonSerializer.Serialize(new { result = 0, licenseKey = new { ProductId, Key = LicenseCode, F1 = true } });
        using var server = new LoopbackServer(200, "OK", envelope);
        WithDefaultServer(server, () =>
        {
            var license = new LicenseKey { ProductId = ProductId, Key = LicenseCode };
            Assert.IsTrue(license.Refresh(Token, sign));
            Assert.IsTrue(license.F1);
            Assert.IsNull(license.RawResponse);
            StringAssert.Contains(server.Request!, "Sign=" + sign);
            StringAssert.Contains(server.Request!, "SignMethod=LinqSign");
        });
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(5)]
    public void OnlySuccessfulRefreshInvalidatesTheOriginalFloatingUsage(int refreshedLimit)
    {
        string Response(int limit, int? used) => JsonSerializer.Serialize(new
        {
            result = 0,
            licenseKey = new { ProductId, Key = LicenseCode, MaxNoOfMachines = limit },
            metadata = used.HasValue ? new { UsedFloatingMachines = used.Value } : null
        });

        using var server = new LoopbackServer(200, "OK", Response(5, 4), "{\"result\":1}",
            Response(refreshedLimit, null), Response(refreshedLimit, 1));
        WithDefaultServer(server, () =>
        {
            var request = new ActivateModel
            {
                ProductId = ProductId, Key = LicenseCode, MachineCode = "fixture-device",
                FloatingTimeInterval = 120, Metadata = true, OSInfo = ""
            };
            var original = Key.Activate(Token, request);
            Assert.AreEqual(1, Helpers.GetFloatingLicenseInformation(request, original).AvailableDevices);

            Assert.IsFalse(original.LicenseKey.Refresh(Token));
            Assert.IsTrue(Helpers.TryGetFloatingLicenseInformation(request, original, out var before));
            Assert.AreEqual(1, before.AvailableDevices);

            Assert.IsTrue(original.LicenseKey.Refresh(Token));
            Assert.AreEqual(refreshedLimit, original.LicenseKey.MaxNoOfMachines);
            Assert.AreEqual(4, original.Metadata.UsedFloatingMachines);
            Assert.IsFalse(Helpers.TryGetFloatingLicenseInformation(request, original, out var stale));
            Assert.IsNull(stale);
            Assert.Throws<ArgumentException>(() => Helpers.GetFloatingLicenseInformation(request, original));

            var current = Key.GetKey(Token, new KeyInfoModel
            {
                ProductId = ProductId, Key = LicenseCode, Metadata = true,
                FloatingTimeInterval = request.FloatingTimeInterval
            });
            Assert.IsTrue(Helpers.TryGetFloatingLicenseInformation(request, current, out var fresh));
            Assert.AreEqual(refreshedLimit - 1, fresh.AvailableDevices);
            Assert.IsFalse(Helpers.TryGetFloatingLicenseInformation(request, original, out _));
        });
    }

    [TestMethod]
    public void GetKeyRequestsFloatingUsageWithoutActivatingAMachine()
    {
        var envelope = JsonSerializer.Serialize(new
        {
            result = 0, licenseKey = new { ProductId, Key = LicenseCode },
            metadata = new { UsedFloatingMachines = 2 }
        });
        using var server = new LoopbackServer(200, "OK", envelope);
        var request = new KeyInfoModel
        {
            ProductId = ProductId, Key = LicenseCode, Metadata = true, LicenseServerUrl = server.BaseUrl
        };
        Assert.AreEqual(0, request.FloatingTimeInterval);
        request.FloatingTimeInterval = 120;

        var result = Key.GetKey(Token, request);

        Assert.AreEqual(ResultType.Success, result.Result, result.Message);
        Assert.AreEqual(2, result.Metadata.UsedFloatingMachines);
        StringAssert.Contains(server.Request!, "/key/getkey/");
        StringAssert.Contains(server.Request!, "Metadata=True");
        StringAssert.Contains(server.Request!, "FloatingTimeInterval=120");
        Assert.IsFalse(server.Request!.Contains("MachineCode=", StringComparison.Ordinal));
    }

    [TestMethod]
    public void RsaOverloadsVerifySignedResponses()
    {
        using var signer = RSA.Create(2048);
        var publicKey = signer.ToXmlString(false);
        VerifyModelRequests(publicKey, RsaEnvelope(signer, null), mlDsa: false);
    }

    [TestMethod]
    public void VerifiedRsaActivationWithHiddenLimitDoesNotReportSeatAvailability()
    {
        using var signer = RSA.Create(2048);
        var metadata = new KeyMetadata { ActivatedMachines = -1, UsedFloatingMachines = 2 };
        SignMetadata(signer, metadata);
        using var server = new LoopbackServer(200, "OK", RsaEnvelope(signer, metadata, limit: 0));
        var request = new ActivateModel
        {
            ProductId = ProductId, Key = LicenseCode, FloatingTimeInterval = 120,
            Metadata = true, OSInfo = "", LicenseServerUrl = server.BaseUrl
        };
        var result = Key.Activate(Token, request, signer.ToXmlString(false));

        Assert.AreEqual(ResultType.Success, result.Result, result.Message);
        Assert.AreEqual(2, result.Metadata.UsedFloatingMachines);
        Assert.IsFalse(Helpers.TryGetFloatingLicenseInformation(request, result, out var seats));
        Assert.IsNull(seats);
        Assert.Throws<ArgumentException>(() => Helpers.GetFloatingLicenseInformation(request, result));
    }

    private static string RsaEnvelope(RSA signer, KeyMetadata? metadata, int limit = 5)
    {
        var claims = Claims();
        claims["MaxNoOfMachines"] = limit;
        return SignRsaClaims(signer, claims, metadata);
    }

    private static string SignRsaClaims(RSA signer, object claims, KeyMetadata? metadata)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(claims);
        return JsonSerializer.Serialize(new
        {
            result = 0,
            licenseKey = Convert.ToBase64String(payload),
            signature = Convert.ToBase64String(signer.SignData(payload, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)),
            metadata
        });
    }

    [TestMethod]
    [DataRow("valid", ResultType.Success)]
    [DataRow("unsigned", ResultType.Error)]
    [DataRow("modified", ResultType.Error)]
    [DataRow("malformed", ResultType.Error)]
    [DataRow("wrong-key", ResultType.Error)]
    public void VerifiedRsaRequestsRequireAuthenticMetadataWhenPresent(string variant, ResultType expected)
    {
        using var signer = RSA.Create(2048);
        var publicKey = signer.ToXmlString(false);
        var metadata = new KeyMetadata { ActivatedMachines = 3, UsedFloatingMachines = 1 };
        if (variant == "wrong-key")
        {
            using var other = RSA.Create(2048);
            SignMetadata(other, metadata);
        }
        else if (variant != "unsigned")
        {
            SignMetadata(signer, metadata);
        }

        if (variant == "modified")
            metadata.UsedFloatingMachines++;
        if (variant == "malformed")
            metadata.Signature = "invalid";

        var envelope = RsaEnvelope(signer, metadata);
        using var activateServer = new LoopbackServer(200, "OK", envelope);
        using var getServer = new LoopbackServer(200, "OK", envelope);
        var activation = Key.Activate(Token, new ActivateModel
        {
            ProductId = ProductId, Key = LicenseCode, Metadata = true, OSInfo = "", LicenseServerUrl = activateServer.BaseUrl
        }, publicKey);
        var current = Key.GetKey(Token, new KeyInfoModel
        {
            ProductId = ProductId, Key = LicenseCode, Metadata = true, LicenseServerUrl = getServer.BaseUrl
        }, publicKey);

        foreach (var result in new[] { activation, current })
        {
            Assert.AreEqual(expected, result.Result, result.Message);
            if (expected == ResultType.Success)
            {
                Assert.AreEqual(LicenseCode, result.LicenseKey.Key);
                Assert.AreEqual(1, result.Metadata.UsedFloatingMachines);
            }
            else
            {
                Assert.IsNull(result.LicenseKey);
                Assert.IsNull(result.Metadata);
            }
        }
    }

#if NET10_0_OR_GREATER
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
    public void MlDsaActivationFileMatchesLicenseKeyIgnoringCaseOnly()
    {
        var (publicKey, envelope) = SignMlDsa(Claims(), true);
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, envelope);
            var license = LicenseServerMlDsa.VerifyActivationFile(path, publicKey, ProductId, MixedCaseCode);
            Assert.AreEqual(LicenseCode, (string?)license["Key"]);
            Assert.Throws<CryptographicException>(() =>
                LicenseServerMlDsa.VerifyActivationFile(path, publicKey, ProductId, LicenseCode + "-other"));
        }
        finally
        {
            File.Delete(path);
        }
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
        return SignMlDsa(signer, claims, usePem);
    }

    private static (string PublicKey, string Envelope) SignMlDsa(MLDsa signer, object claims, bool usePem)
    {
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
#endif

    [TestMethod]
    [DataRow("")]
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
    public void RsaOverloadsRejectLicensesSignedByAnotherKey()
    {
        using var signer = RSA.Create(2048);
        using var other = RSA.Create(2048);
        var publicKey = other.ToXmlString(false);
        var envelope = RsaEnvelope(signer, null);

        using var server = new LoopbackServer(200, "OK", envelope, envelope);
        var activation = Key.Activate(Token, new ActivateModel
        {
            ProductId = ProductId, Key = LicenseCode, LicenseServerUrl = server.BaseUrl, OSInfo = ""
        }, publicKey);
        var current = Key.GetKey(Token, new KeyInfoModel
        {
            ProductId = ProductId, Key = LicenseCode, LicenseServerUrl = server.BaseUrl
        }, publicKey);

        foreach (var result in new[] { activation, current })
        {
            Assert.AreEqual(ResultType.Error, result.Result);
            Assert.IsNull(result.LicenseKey);
        }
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
            Key = MixedCaseCode,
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
        if (mlDsa)
        {
            // The signed fixture includes metadata but omits the floating usage count.
            Assert.AreEqual(-1, activated.Metadata.UsedFloatingMachines);
            Assert.IsFalse(Helpers.TryGetFloatingLicenseInformation(activation, activated, out _));
            Assert.Throws<ArgumentException>(() => Helpers.GetFloatingLicenseInformation(activation, activated));
        }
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
            Key = MixedCaseCode,
            FieldsToReturn = 7,
            Metadata = true,
            FloatingTimeInterval = activation.FloatingTimeInterval,
            LicenseServerUrl = getServer.BaseUrl
        }, publicKey);
        AssertVerified(current, publicKey, mlDsa, expectedLimit);
        AssertRequest(getServer, "getkey", mlDsa);
        StringAssert.Contains(getServer.Request!, "FloatingTimeInterval=120");
        Assert.IsFalse(getServer.Request!.Contains("MachineCode=", StringComparison.Ordinal));

        using var mismatchServer = new LoopbackServer(200, "OK", envelope);
        var mismatch = Key.GetKey(Token, new KeyInfoModel
        {
            ProductId = ProductId + 1,
            Key = MixedCaseCode,
            LicenseServerUrl = mismatchServer.BaseUrl
        }, publicKey);
        Assert.AreEqual(ResultType.Error, mismatch.Result);
        Assert.IsNull(mismatch.LicenseKey);

        using var otherKeyServer = new LoopbackServer(200, "OK", envelope);
        var otherKey = Key.GetKey(Token, new KeyInfoModel
        {
            ProductId = ProductId,
            Key = LicenseCode + "-other",
            LicenseServerUrl = otherKeyServer.BaseUrl
        }, publicKey);
        Assert.AreEqual(ResultType.Error, otherKey.Result);
        Assert.IsNull(otherKey.LicenseKey);

#if NET10_0_OR_GREATER
        using var configuredActivateServer = new LoopbackServer(200, "OK", envelope);
        var configuredActivate = new ConfiguredKey(publicKey, serverUrl: configuredActivateServer.BaseUrl);
        Assert.AreEqual(LicenseCode, (string?)configuredActivate.Activate(Token, ProductId, MixedCaseCode, "fixture-device")["Key"]);

        using var configuredGetServer = new LoopbackServer(200, "OK", envelope);
        var configuredGetKey = new ConfiguredKey(publicKey, serverUrl: configuredGetServer.BaseUrl);
        Assert.AreEqual(LicenseCode, (string?)configuredGetKey.GetKey(Token, ProductId, MixedCaseCode)["Key"]);

        using var configuredOtherServer = new LoopbackServer(200, "OK", envelope);
        var configuredOther = new ConfiguredKey(publicKey, serverUrl: configuredOtherServer.BaseUrl);
        Assert.Throws<CryptographicException>(() => configuredOther.GetKey(Token, ProductId, LicenseCode + "-other"));
#endif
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

        RejectChange(key => key.Key = MixedCaseCode);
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
        StringAssert.Contains(server.Request, "Key=" + MixedCaseCode);
        StringAssert.Contains(server.Request, "Sign=True");
        StringAssert.Contains(server.Request, "SignMethod=StringSign");
        StringAssert.Contains(server.Request, "Metadata=True");
        Assert.AreEqual(mlDsa, server.Request.Contains("LicenseFormat=MLDsaV1", StringComparison.Ordinal));
    }
}
