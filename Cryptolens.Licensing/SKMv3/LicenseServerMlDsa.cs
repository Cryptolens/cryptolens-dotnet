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
        internal const string Format = "MLDsaV1";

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
        /// Verifies the response and returns the signed license claims. Pass the License Server's
        /// trusted ML-DSA-44 public key as one line of Base64 text or in PEM format.
        /// The application must enforce its license rules.
        /// </summary>
        public static JObject Verify(SignedResponse response, string trustedPublicKeyPem, int productId, string licenseKey)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(licenseKey);
            var signed = VerifySignedPayload(response, trustedPublicKeyPem, Format);
            if (!(signed["license"] is JObject license) ||
                license["ProductId"]?.Type != JTokenType.Integer || (int)license["ProductId"] != productId ||
                license["Key"]?.Type != JTokenType.String ||
                !string.Equals((string)license["Key"], licenseKey, StringComparison.OrdinalIgnoreCase))
            {
                throw new CryptographicException("The signed license claims do not match the request.");
            }

            return license;
        }

        /// <summary>
        /// Verifies a hosted .skm activation file using the publisher's trusted ML-DSA-44 public key.
        /// Pass the key as one line of Base64 text or in PEM format.
        /// Apply expiry, machine and other license rules to the returned claims.
        /// </summary>
        public static JObject VerifyActivationFile(string path, string trustedPublisherKeyPem, int productId, string licenseKey)
        {
            using var file = File.OpenRead(path);
            if (file.Length > 8 * 1024 * 1024)
                throw new InvalidDataException("The activation file exceeds 8 MiB.");

            var bytes = new byte[(int)file.Length];
            file.ReadExactly(bytes);
            if (file.ReadByte() != -1)
                throw new InvalidDataException("The activation file changed while it was being read.");

            using var json = new StringReader(new UTF8Encoding(false, true).GetString(bytes));
            using var reader = new JsonTextReader(json) { DateParseHandling = DateParseHandling.None };
            var envelope = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if (reader.Read() || envelope["result"]?.Type != JTokenType.Integer || (long)envelope["result"] != 0 ||
                envelope["signedPayload"]?.Type != JTokenType.String || envelope["signature"]?.Type != JTokenType.String)
                throw new CryptographicException("The activation file does not contain an ML-DSA license.");

            return Verify(new SignedResponse
            {
                Result = ResultType.Success,
                SignedPayload = (string)envelope["signedPayload"],
                Signature = (string)envelope["signature"]
            }, trustedPublisherKeyPem, productId, licenseKey);
        }

        internal static LicenseKey VerifySavedLicense(RawResponse response, string trustedKey, out JObject metadata)
        {
            var signed = VerifySignedPayload(new SignedResponse
            {
                Result = response.Result,
                Message = response.Message,
                SignedPayload = response.SignedPayload,
                Signature = response.Signature
            }, trustedKey, Format);

            if (signed["license"] is not JObject claims ||
                claims["ProductId"]?.Type != JTokenType.Integer || claims["Key"]?.Type != JTokenType.String ||
                claims["Expires"]?.Type != JTokenType.Integer || claims["Block"]?.Type != JTokenType.Boolean)
            {
                throw new CryptographicException("The saved license lacks claims required by the LicenseKey model.");
            }

            // A restricted response can omit the limit. Zero explicitly means unlimited.
            var limit = claims["MaxNoOfMachines"];
            if (limit != null && (limit.Type != JTokenType.Integer || (int)limit < 0))
                throw new CryptographicException("The signed machine limit is invalid.");

            var license = claims.ToObject<LicenseKeyPI>().ToLicenseKey();
            if (limit == null)
                license.MaxNoOfMachines = -1;

            license.SetVerifiedResponse(response, trustedKey);
            metadata = signed["metadata"] as JObject;
            return license;
        }

        internal static MLDsa ReadPublicKey(string keyText)
        {
            if (!IsSupported)
                throw new PlatformNotSupportedException("The current cryptographic provider does not support ML-DSA.");

            keyText = keyText.Trim();
#pragma warning disable SYSLIB5006
            return keyText.Contains("-----BEGIN ", StringComparison.Ordinal)
                ? MLDsa.ImportFromPem(keyText)
                : MLDsa.ImportSubjectPublicKeyInfo(Convert.FromBase64String(keyText));
#pragma warning restore SYSLIB5006
        }

        internal static JObject VerifySignedPayload(SignedResponse response, string trustedPublicKeyPem, string format)
        {
            ArgumentNullException.ThrowIfNull(response);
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
            using var publicKey = ReadPublicKey(trustedPublicKeyPem);
            var keyId = Convert.ToHexString(SHA256.HashData(publicKey.ExportSubjectPublicKeyInfo())).ToLowerInvariant();
#pragma warning restore SYSLIB5006
            if (publicKey.Algorithm != MLDsaAlgorithm.MLDsa44 || !publicKey.VerifyData(payload, signature))
                throw new CryptographicException("The ML-DSA signature is invalid.");

            using var json = new StringReader(new UTF8Encoding(false, true).GetString(payload));
            using var reader = new JsonTextReader(json) { DateParseHandling = DateParseHandling.None };
            var signed = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if (reader.Read() || signed["format"]?.Type != JTokenType.String || (string)signed["format"] != format ||
                signed["algorithm"]?.Type != JTokenType.String || (string)signed["algorithm"] != "ML-DSA-44" ||
                signed["keyId"]?.Type != JTokenType.String || (string)signed["keyId"] != keyId)
            {
                throw new CryptographicException("The signed license claims do not match the request.");
            }

            return signed;
        }

        /// <summary>The transport envelope to save for offline verification.</summary>
        public sealed class SignedResponse : BasicResult
        {
            public string SignedPayload { get; set; }
            public string Signature { get; set; }
        }

        internal static string ValidateServerUrl(string serverUrl)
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
