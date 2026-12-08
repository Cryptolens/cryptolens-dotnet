#if NET10_0_OR_GREATER
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SKM.V3.Internal;
using SKM.V3.Methods;
using SKM.V3.Models;

namespace SKM.V3.Accounts
{
    public partial class UserAccount
    {
        private const string MlDsaCollectionFormat = "MLDsaLicenseKeysV1";

        /// <summary>
        /// Requests a delegated access token with ML-DSA-44 and verifies the signed license collection
        /// using the vendor's trusted publisher public key in SubjectPublicKeyInfo PEM format.
        /// Pass a previously issued delegated access token in <paramref name="existingToken"/> to skip browser authorization.
        /// </summary>
        public static GetLicenseKeysMlDsaResult GetLicenseKeysMlDsa(string machineCode, string token, string appName,
            int tokenExpires, string publisherPublicKeyPem, string existingToken = null)
        {
            return GetLicenseKeysMlDsaCore(machineCode, token, appName, tokenExpires, publisherPublicKeyPem,
                existingToken, AuthMethods.OpenBrowser);
        }

        internal static GetLicenseKeysMlDsaResult GetLicenseKeysMlDsaCore(string machineCode, string token, string appName,
            int tokenExpires, string publisherPublicKeyPem, string existingToken, Action<string> openBrowser)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(publisherPublicKeyPem);
            var result = new GetLicenseKeysMlDsaResult { LicenseKeyToken = existingToken };
            if (!LicenseServerMlDsa.IsSupported)
            {
                result.Error = "The current cryptographic provider does not support ML-DSA.";
                return result;
            }

            if (string.IsNullOrEmpty(existingToken))
            {
                var authorization = AuthMethods.GetMlDsaToken(machineCode, token, appName, tokenExpires, openBrowser);
                if (authorization?.Result != ResultType.Success || string.IsNullOrEmpty(authorization.Token))
                {
                    result.Error = authorization?.Message ?? "Could not obtain a delegated access token.";
                    return result;
                }

                result.LicenseKeyToken = authorization.Token;
            }

            var response = HelperMethods.SendRequestToWebAPI3<LicenseServerMlDsa.SignedResponse>(
                new MlDsaLicenseKeysRequest { MachineCode = machineCode }, "user/GetLicenseKeys", result.LicenseKeyToken);
            if (response?.Result != ResultType.Success)
            {
                result.Error = response?.Message ?? "Could not retrieve the delegated license collection.";
                return result;
            }

            try
            {
                var claims = LicenseServerMlDsa.VerifySignedPayload(response, publisherPublicKeyPem, MlDsaCollectionFormat);
                VerifyLicenseCollection(claims, machineCode, result);
            }
            catch (Exception ex) when (ex is CryptographicException or JsonException or ArgumentException or FormatException or OverflowException)
            {
                result.Error = "The ML-DSA license collection could not be verified.";
            }

            return result;
        }

        private static void VerifyLicenseCollection(JObject claims, string machineCode, GetLicenseKeysMlDsaResult result)
        {
            if (claims["signDate"]?.Type != JTokenType.Integer ||
                claims["licenses"] is not JArray licenses ||
                claims["activatedMachineCodes"] is not JArray machineCodes ||
                machineCodes.Any(code => code.Type != JTokenType.String))
            {
                throw new CryptographicException("Invalid signed collection claims.");
            }

            var signedAt = DateTimeOffset.FromUnixTimeSeconds((long)claims["signDate"]);
            var now = DateTimeOffset.UtcNow;
            if (signedAt < now.AddMinutes(-5) || signedAt > now.AddSeconds(30))
                throw new CryptographicException("The signed collection is outside the permitted time window.");

            if (machineCodes.Count > 0 && !machineCodes.Any(code => string.Equals((string)code, machineCode, StringComparison.Ordinal)))
            {
                result.Error = "This machine code has not been authorized.";
                return;
            }

            var verifiedLicenses = new List<JObject>(licenses.Count);
            foreach (var item in licenses)
            {
                if (item is not JObject license ||
                    license["ProductId"]?.Type != JTokenType.Integer || (int)license["ProductId"] <= 0 ||
                    license["Key"]?.Type != JTokenType.String || string.IsNullOrWhiteSpace((string)license["Key"]))
                {
                    throw new CryptographicException("The signed collection contains an invalid license identity.");
                }

                verifiedLicenses.Add(license);
            }

            result.Licenses = verifiedLicenses.AsReadOnly();
        }

        private sealed class MlDsaLicenseKeysRequest : GetLicenseKeysModel
        {
            public string LicenseFormat => "MLDsaV1";
        }
    }
}

namespace SKM.V3.Models
{
    /// <summary>Returns verified platform-independent license claims and the reusable delegated access token.</summary>
    public sealed class GetLicenseKeysMlDsaResult
    {
        /// <summary>Authenticated claims. Fields hidden by access-token restrictions can be absent.</summary>
        public IReadOnlyList<JObject> Licenses { get; internal set; }

        public string Error { get; internal set; }

        public string LicenseKeyToken { get; internal set; }
    }
}
#endif
