#if NET10_0_OR_GREATER
using System;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json.Linq;
using SKM.V3.Internal;
using SKM.V3.Models;

namespace SKM.V3.Methods
{
    public enum LicenseSignatureAlgorithm
    {
        Rsa,
        MlDsa44,
        Auto
    }

    /// <summary>Activate and retrieve licenses with a pinned signing key.</summary>
    public sealed class ConfiguredKey
    {
        private readonly string publicKey;
        private readonly string serverUrl;
        private readonly LicenseSignatureAlgorithm algorithm;

        public ConfiguredKey(string publicKey, LicenseSignatureAlgorithm algorithm = LicenseSignatureAlgorithm.Auto,
            string serverUrl = "https://api.cryptolens.io")
        {
            this.algorithm = ValidatePublicKey(publicKey, algorithm);
            this.publicKey = publicKey;
            this.serverUrl = LicenseServerMlDsa.ValidateServerUrl(serverUrl);
        }

        internal static LicenseSignatureAlgorithm ValidatePublicKey(string publicKey,
            LicenseSignatureAlgorithm algorithm = LicenseSignatureAlgorithm.Auto)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(publicKey);
            if (algorithm == LicenseSignatureAlgorithm.Auto)
            {
                algorithm = publicKey.TrimStart().StartsWith("<", StringComparison.Ordinal)
                    ? LicenseSignatureAlgorithm.Rsa
                    : LicenseSignatureAlgorithm.MlDsa44;
            }

            if (algorithm == LicenseSignatureAlgorithm.Rsa)
            {
                using var rsa = RSA.Create();
                rsa.ImportParameters(SecurityMethods.FromXMLString(publicKey));
            }
            else if (algorithm == LicenseSignatureAlgorithm.MlDsa44)
            {
                using var key = LicenseServerMlDsa.ReadPublicKey(publicKey);
                if (key.Algorithm != MLDsaAlgorithm.MLDsa44)
                    throw new CryptographicException("A trusted ML-DSA-44 public key is required.");
            }
            else
            {
                throw new ArgumentOutOfRangeException(nameof(algorithm));
            }

            return algorithm;
        }

        public JObject Activate(string token, int productId, string licenseKey, string machineCode, int floatingTimeInterval = 0)
        {
            if (algorithm == LicenseSignatureAlgorithm.MlDsa44)
                return LicenseServerMlDsa.Verify(LicenseServerMlDsa.Activate(serverUrl, token, productId, licenseKey,
                    machineCode, floatingTimeInterval), publicKey, productId, licenseKey);

            var response = HelperMethods.SendRequestToWebAPI3<RawResponse>(new ActivateModel
            {
                LicenseServerUrl = serverUrl,
                ProductId = productId,
                Key = licenseKey,
                MachineCode = machineCode,
                FloatingTimeInterval = floatingTimeInterval,
                Sign = true,
                SignMethod = SignMethod.StringSign
            }, "key/activate/", token, modelVersion: 3);
            return VerifyRsa(response, productId, licenseKey);
        }

        public JObject GetKey(string token, int productId, string licenseKey)
        {
            if (algorithm == LicenseSignatureAlgorithm.MlDsa44)
                return LicenseServerMlDsa.Verify(LicenseServerMlDsa.GetKey(serverUrl, token, productId, licenseKey),
                    publicKey, productId, licenseKey);

            var response = HelperMethods.SendRequestToWebAPI3<RawResponse>(new KeyInfoModel
            {
                LicenseServerUrl = serverUrl,
                ProductId = productId,
                Key = licenseKey,
                Sign = true,
                SignMethod = SignMethod.StringSign
            }, "key/getkey/", token, modelVersion: 3);
            return VerifyRsa(response, productId, licenseKey);
        }

        private JObject VerifyRsa(RawResponse response, int productId, string licenseKey)
        {
            if (response == null || response.Result != ResultType.Success)
                throw new InvalidOperationException(response?.Message ?? "The license request failed.");

            if (string.IsNullOrEmpty(response.LicenseKey) || string.IsNullOrEmpty(response.Signature))
                throw new CryptographicException("The response does not contain a signed RSA license.");

            var license = LicenseKey.FromResponse(publicKey, response);
            if (license == null || license.ProductId != productId ||
                !string.Equals(license.Key, licenseKey, StringComparison.OrdinalIgnoreCase))
                throw new CryptographicException("The signed RSA license is invalid or does not match the request.");

            return JObject.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(response.LicenseKey)));
        }
    }
}
#endif
