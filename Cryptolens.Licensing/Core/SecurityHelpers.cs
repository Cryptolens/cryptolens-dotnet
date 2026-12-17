using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml;

namespace SKM.V3.Internal
{
    /// <summary>
    /// Helpers for importing RSA public keys and verifying signed data.
    /// </summary>
    public class SecurityMethods
    {
#if NET35
        internal static RSACryptoServiceProvider CreateSha2Provider()
        {
            // The default .NET 3.5 provider may lack SHA-256 and SHA-512 support.
            const int provRsaAes = 24;
            return new RSACryptoServiceProvider(2048, new CspParameters(provRsaAes))
            {
                PersistKeyInCsp = false
            };
        }
#endif

        internal static void ValidateRsaPublicKey(string publicKey)
        {
            using (var rsa = RSA.Create())
            {
#if NETFRAMEWORK
                rsa.FromXmlString(publicKey);
#else
                rsa.ImportParameters(FromXMLString(publicKey));
#endif
            }
        }

        public static VerificationResult VerifyObject(string signature, RSA rsa)
        {
            if (string.IsNullOrEmpty(signature))
                return null;

            var obj = JsonConvert.DeserializeObject<SignatureV1>(UTF8Encoding.UTF8.GetString(Convert.FromBase64String(signature)));

            if (obj == null || string.IsNullOrEmpty(obj.Data) || string.IsNullOrEmpty(obj.Signature))
                return null;

            var dataBytes = Convert.FromBase64String(obj.Data);
            var sigBytes = Convert.FromBase64String(obj.Signature);

#if NET35
            var provider = rsa as RSACryptoServiceProvider;
            if (provider == null || !provider.VerifyData(dataBytes, "SHA512", sigBytes))
                return null;

            var signDate = new DateTime(1970, 1, 1).AddSeconds(obj.Date).Date;
#else
            if (!rsa.VerifyData(dataBytes, sigBytes, HashAlgorithmName.SHA512, RSASignaturePadding.Pkcs1))
                return null;

            var signDate = DateTimeOffset.FromUnixTimeSeconds(obj.Date).Date;
#endif
            return new VerificationResult { Object = Encoding.UTF8.GetString(dataBytes), SignDate = signDate };
        }

#if (NETSTANDARD2_0 || NET47 || NET471 || NET48 || NET10_0_OR_GREATER)

        /// <summary>
        /// Retrieves the public key parameters from XML string. Used for compatibility with .NET Framework ToXMLString.
        /// </summary>
        public static RSAParameters FromXMLString(string xmlPublicKey)
        {
            // inspired by https://gist.github.com/Jargon64/5b172c452827e15b21882f1d76a94be4/

            RSAParameters parameters = new RSAParameters();

            XmlDocument xmlDoc = new XmlDocument();
            xmlDoc.LoadXml(xmlPublicKey);

            if (xmlDoc.DocumentElement.Name.Equals("RSAKeyValue"))
            {
                foreach (XmlNode node in xmlDoc.DocumentElement.ChildNodes)
                {
                    switch (node.Name)
                    {
                        case "Modulus": parameters.Modulus = Convert.FromBase64String(node.InnerText); break;
                        case "Exponent": parameters.Exponent = Convert.FromBase64String(node.InnerText); break;
                    }
                }
            }
            else
            {
                throw new CryptographicException("Invalid XML RSA key.");
            }

            return parameters;

        }
#endif
    }

    public class SignatureV1
    {
        public string Data { get; set; }

        public string Signature { get; set; }

        public long Date { get; set; }

        public int Version { get; set; }
    }

    public class VerificationResult
    {
        public string Object { get; set; }

        public DateTime SignDate { get; set; }
    }
}
