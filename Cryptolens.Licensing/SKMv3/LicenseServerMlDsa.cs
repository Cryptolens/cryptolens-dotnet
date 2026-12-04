#if NET10_0_OR_GREATER
using System;
using System.Security.Cryptography;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SKM.V3.Internal;
using SKM.V3.Models;

namespace SKM.V3.Methods
{
    /// <summary>Requests and verifies ML-DSA licenses from an on-premises License Server.</summary>
    public static class LicenseServerMlDsa
    {
        private const string Format = "MLDsaV1";

        /// <summary>Indicates whether the current operating system supports ML-DSA.</summary>
        public static bool IsSupported => MLDsa.IsSupported;

        /// <summary>Requests a local activation response for later verification or storage.</summary>
        public static SignedResponse Activate(string serverUrl, string token, int productId, string licenseKey,
            string machineCode, int floatingTimeInterval = 0)
        {
            var baseUrl = ValidateServerUrl(serverUrl);
            return HelperMethods.SendRequestToWebAPI3<SignedResponse>(new MlDsaActivateModel
            {
                LicenseServerUrl = baseUrl,
                ProductId = productId,
                Key = licenseKey,
                MachineCode = machineCode,
                FloatingTimeInterval = floatingTimeInterval,
                Sign = true,
                SignMethod = SignMethod.StringSign
            }, "key/activate/", token, modelVersion: 3);
        }

        /// <summary>Requests a local license response for later verification or storage.</summary>
        public static SignedResponse GetKey(string serverUrl, string token, int productId, string licenseKey)
        {
            var baseUrl = ValidateServerUrl(serverUrl);
            return HelperMethods.SendRequestToWebAPI3<SignedResponse>(new MlDsaKeyInfoModel
            {
                LicenseServerUrl = baseUrl,
                ProductId = productId,
                Key = licenseKey,
                Sign = true,
                SignMethod = SignMethod.StringSign
            }, "key/getkey/", token, modelVersion: 3);
        }

        /// <summary>
        /// Verifies the response against a trusted server public key in SubjectPublicKeyInfo PEM format
        /// and returns the signed license claims. The application must enforce its license rules.
        /// </summary>
        public static JObject Verify(SignedResponse response, string trustedPublicKeyPem, int productId, string licenseKey)
        {
            ArgumentNullException.ThrowIfNull(response);
            ArgumentException.ThrowIfNullOrWhiteSpace(licenseKey);
            if (response.Result != ResultType.Success)
                throw new InvalidOperationException(response.Message ?? "The License Server request failed.");

            if (string.IsNullOrEmpty(response.SignedPayload) || string.IsNullOrEmpty(response.Signature))
                throw new CryptographicException("The response does not contain an ML-DSA license.");

            if (!IsSupported)
                throw new PlatformNotSupportedException("The current cryptographic provider does not support ML-DSA.");

            var payload = Convert.FromBase64String(response.SignedPayload);
            var signature = Convert.FromBase64String(response.Signature);

            // These key import and export methods are experimental in .NET 10.
#pragma warning disable SYSLIB5006
            using var publicKey = MLDsa.ImportFromPem(trustedPublicKeyPem);
            var keyId = Convert.ToHexString(SHA256.HashData(publicKey.ExportSubjectPublicKeyInfo())).ToLowerInvariant();
#pragma warning restore SYSLIB5006
            if (publicKey.Algorithm != MLDsaAlgorithm.MLDsa44 || !publicKey.VerifyData(payload, signature))
                throw new CryptographicException("The ML-DSA signature is invalid.");

            using var json = new StringReader(new UTF8Encoding(false, true).GetString(payload));
            using var reader = new JsonTextReader(json) { DateParseHandling = DateParseHandling.None };
            var signed = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if ((string)signed["format"] != Format || (string)signed["algorithm"] != "ML-DSA-44" ||
                (string)signed["keyId"] != keyId || !(signed["license"] is JObject license) ||
                license["ProductId"]?.Type != JTokenType.Integer || (int)license["ProductId"] != productId ||
                license["Key"]?.Type != JTokenType.String || (string)license["Key"] != licenseKey)
            {
                throw new CryptographicException("The signed license claims do not match the request.");
            }

            return license;
        }

        /// <summary>The transport envelope to save for offline verification.</summary>
        public sealed class SignedResponse : BasicResult
        {
            public string SignedPayload { get; set; }
            public string Signature { get; set; }
        }

        private static string ValidateServerUrl(string serverUrl)
        {
            if (!Uri.TryCreate(serverUrl, UriKind.Absolute, out var address) ||
                (address.Scheme != Uri.UriSchemeHttps && address.Scheme != Uri.UriSchemeHttp) ||
                !string.IsNullOrEmpty(address.UserInfo) || !string.IsNullOrEmpty(address.Query) ||
                !string.IsNullOrEmpty(address.Fragment))
            {
                throw new ArgumentException("Supply an HTTP or HTTPS License Server base URL.", nameof(serverUrl));
            }

            return address.AbsoluteUri.TrimEnd('/');
        }

        private sealed class MlDsaActivateModel : ActivateModel
        {
            public string LicenseFormat => Format;
        }

        private sealed class MlDsaKeyInfoModel : KeyInfoModel
        {
            public string LicenseFormat => Format;
        }
    }
}
#endif
