#if NET10_0_OR_GREATER
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using SKM.V3.Models;

namespace SKM.V3.Methods
{
    /// <summary>Encrypts usage batches for the Devolens offline usage API.</summary>
    public static class OfflineUsageMlKem
    {
        private const string Format = "MLKem768Aes256GcmV1";

        /// <summary>Indicates whether the current cryptographic provider supports ML-KEM.</summary>
        public static bool IsSupported => MLKem.IsSupported;

        /// <summary>Creates a request for Data.UploadValues. Keep the same batch ID and entries when retrying.</summary>
        public static UploadValuesToKeyModel CreateUpload(string publicKeyPem, int productId, string licenseKey,
            Guid batchId, IEnumerable<(long DataObjectId, int Increment)> entries)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(publicKeyPem);
            ArgumentException.ThrowIfNullOrWhiteSpace(licenseKey);
            ArgumentNullException.ThrowIfNull(entries);
            if (productId <= 0)
                throw new ArgumentOutOfRangeException(nameof(productId));
            if (batchId == Guid.Empty)
                throw new ArgumentException("Supply a persistent batch ID.", nameof(batchId));

            var operations = entries.Take(1001).Select(entry =>
                new { dataObjectId = entry.DataObjectId, increment = entry.Increment }).ToArray();
            if (operations.Length < 1 || operations.Length > 1000 ||
                operations.Any(entry => entry.dataObjectId <= 0 || entry.increment == int.MinValue))
                throw new ArgumentException("Supply 1 to 1000 valid usage entries.", nameof(entries));

            if (!PemEncoding.TryFind(publicKeyPem, out var fields) ||
                !publicKeyPem.AsSpan()[fields.Label].SequenceEqual("PUBLIC KEY"))
                throw new ArgumentException("Supply an ML-KEM public key in SubjectPublicKeyInfo PEM.", nameof(publicKeyPem));

            var publicKeyDer = Convert.FromBase64String(publicKeyPem[fields.Base64Data]);
            // .NET 10 marks ML-KEM SPKI import as experimental.
#pragma warning disable SYSLIB5006
            using var recipient = MLKem.ImportSubjectPublicKeyInfo(publicKeyDer);
#pragma warning restore SYSLIB5006
            if (recipient.Algorithm != MLKemAlgorithm.MLKem768)
                throw new ArgumentException("Supply an ML-KEM-768 public key.", nameof(publicKeyPem));

            var document = new { batchId, entries = operations };
            var plaintext = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(document, Formatting.None, new JsonSerializerSettings()));
            var associatedData = Encoding.UTF8.GetBytes(Format + "\n" + productId.ToString(CultureInfo.InvariantCulture) + "\n" + licenseKey);

            recipient.Encapsulate(out var encapsulation, out var sharedSecret);
            try
            {
                var nonce = RandomNumberGenerator.GetBytes(12);
                var envelope = new byte[encapsulation.Length + nonce.Length + plaintext.Length + 16];
                encapsulation.CopyTo(envelope, 0);
                nonce.CopyTo(envelope, encapsulation.Length);
                var offset = encapsulation.Length + nonce.Length;

                using var aes = new AesGcm(sharedSecret, 16);
                aes.Encrypt(nonce, plaintext, envelope.AsSpan(offset, plaintext.Length),
                    envelope.AsSpan(offset + plaintext.Length, 16), associatedData);

                return new UploadValuesToKeyModel
                {
                    ProductId = productId,
                    Key = licenseKey,
                    DataFormat = Format,
                    Data = Convert.ToBase64String(envelope)
                };
            }
            finally
            {
                CryptographicOperations.ZeroMemory(sharedSecret);
                CryptographicOperations.ZeroMemory(plaintext);
            }
        }
    }
}
#endif
