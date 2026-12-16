using Newtonsoft.Json;
using SKM.V3.Internal;
using SKM.V3.Methods;
using SKM.V3.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;

namespace SKM.V3
{
    /// <summary>
    /// Platform independent version of <see cref="BasicCustomer"/>
    /// that uses Unix time (seconds).
    /// </summary>
    internal class CustomerPI
    {
        public int Id { get; set; }

        public string Name { get; set; }

        public string Email { get; set; }

        public string CompanyName { get; set; }

        public long Created { get; set; }
    }

    internal class ResellerPI
    {
        public int Id { get; set; }
        public int InviteId { get; set; }
        public int ResellerUserId { get; set; }
        public long Created { get; set; }
        public string Name { get; set; }
        public string Url { get; set; }
        public string Email { get; set; }
        public string Phone { get; set; }
        public string Description { get; set; }
    }

    internal class ActivationDataPI
    {
        public string Mid { get; set; }
        public string IP { get; set; }
        public long Time { get; set; }
        public string FriendlyName { get; set; }
        public long? FloatingExpires { get; set; }
    }

    /// <summary>
    /// A platform independent version of <see cref="LicenseKey"/> 
    /// that uses Unix Time (seconds) in all DateTime fields.
    /// </summary>
    [Serializable]
    internal class LicenseKeyPI
    {
        public LicenseKeyPI()
        {
            Notes = "";
        }
        public int ProductId { get; set; }

        public int ID { get; set; }

        public string Key { get; set; }

        public long Created { get; set; }

        public long Expires { get; set; }

        public int Period { get; set; }

        public bool F1 { get; set; }
        public bool F2 { get; set; }
        public bool F3 { get; set; }
        public bool F4 { get; set; }
        public bool F5 { get; set; }
        public bool F6 { get; set; }
        public bool F7 { get; set; }
        public bool F8 { get; set; }

        public string Notes { get; set; }

        public bool Block { get; set; }

        public long GlobalId { get; set; }

        public CustomerPI Customer { get; set; }

        public ResellerPI Reseller { get; set; }

        public List<ActivationDataPI> ActivatedMachines { get; set; }

        public bool TrialActivation { get; set; }

        public int MaxNoOfMachines { get; set; }

        public string AllowedMachines { get; set; }

        public List<DataObject> DataObjects { get; set; }

        public long SignDate { get; set; }

        public LicenseKey ToLicenseKey()
        {
            DateTime epoch = new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc);

            List<ActivationData> activationData = new List<ActivationData>();

            foreach (var item in ActivatedMachines ?? Enumerable.Empty<ActivationDataPI>())
            {
                // Older restricted floating responses could include a null placeholder.
                if (item == null)
                    continue;

                activationData.Add(new ActivationData
                {
                    IP = item.IP,
                    Mid = item.Mid,
                    Time = epoch.AddSeconds(item.Time),
                    FriendlyName = item.FriendlyName,
                    FloatingExpires = item.FloatingExpires.GetValueOrDefault() == 0
                        ? (DateTime?)null : epoch.AddSeconds(item.FloatingExpires.Value)
                });
            }

            return new LicenseKey
            {
                ProductId = ProductId,
                AllowedMachines = AllowedMachines,
                Block = Block,
                Created = epoch.AddSeconds(Created),
                DataObjects = DataObjects,
                F1 = F1,
                F2 = F2,
                F3 = F3,
                F4 = F4,
                F5 = F5,
                F6 = F6,
                F7 = F7,
                F8 = F8,
                GlobalId = GlobalId,
                ID = ID,
                Expires = epoch.AddSeconds(Expires),
                Key = Key,
                MaxNoOfMachines = MaxNoOfMachines,
                Notes = Notes,
                Period = Period,
                SignDate = epoch.AddSeconds(SignDate),
                Signature = "",
                TrialActivation = TrialActivation,
                Customer = Customer != null ?  new Customer() { CompanyName = Customer.CompanyName, Created = epoch.AddSeconds(Customer.Created), Email = Customer.Email, Id = Customer.Id, Name = Customer.Name }: null,
                Reseller = Reseller == null ? null : new Reseller
                {
                    Id = Reseller.Id,
                    InviteId = Reseller.InviteId,
                    ResellerUserId = Reseller.ResellerUserId,
                    Created = epoch.AddSeconds(Reseller.Created),
                    Name = Reseller.Name,
                    Url = Reseller.Url,
                    Email = Reseller.Email,
                    Phone = Reseller.Phone,
                    Description = Reseller.Description
                },
                ActivatedMachines = activationData
            };
        }

    }

    /// <summary>
    /// This class describes a License Key object. You can use it to verify a license, 
    /// store it in a file, or use some of its methods to update it.
    /// </summary>
    /// <remarks>You can use the <br>feature lock</br> to choose which fields should be masked.
    /// On the <a href="https://app.cryptolens.io/docs/api/v3/activate#LicenseKey">activation</a> method page,
    /// you can use the interactive table to choose which fields should be masked. FieldsToReturn will then get a new value,
    /// and this value should then be used in the <br>feature lock</br>.</remarks>
    public class LicenseKey
    {
        public int ProductId { get; set; }

        public int ID { get; set; }

        public string Key { get; set; }

        public DateTime Created { get; set; }

        public DateTime Expires { get; set; }

        public int Period { get; set; }

        public bool F1 { get; set; }
        public bool F2 { get; set; }
        public bool F3 { get; set; }
        public bool F4 { get; set; }
        public bool F5 { get; set; }
        public bool F6 { get; set; }
        public bool F7 { get; set; }
        public bool F8 { get; set; }

        public string Notes { get; set; }

        public bool Block { get; set; }

        public long GlobalId { get; set; }

        public Customer Customer { get; set; }

        public List<ActivationData> ActivatedMachines { get; set; }

        public bool TrialActivation { get; set; }

        /// <summary>
        /// A positive value is the maximum number of machines allowed by the license.
        /// For RSA, <c>0</c> can mean unlimited machines or a limit hidden by field restrictions.
        /// For ML-DSA, <c>0</c> means unlimited machines and <c>-1</c> means the limit was omitted.
        /// </summary>
        public int MaxNoOfMachines { get; set; }

        public string AllowedMachines { get; set; }

        public List<DataObject> DataObjects { get; set; }
        
        public Reseller Reseller { get; set; }

        public DateTime SignDate { get; set; }

        public string Signature { get; set; }

        public RawResponse RawResponse { get; set; }

        // Retain the trusted key and request settings in memory only, never the token.
        [JsonIgnore]
        private string refreshPublicKey;
        [JsonIgnore]
        private KeyInfoModel refreshRequest;

        [JsonIgnore]
        internal bool HasBeenRefreshed { get; private set; }

        internal void SetVerifiedResponse(RawResponse response, string publicKey)
        {
            RawResponse = response;
            refreshPublicKey = publicKey;
            refreshRequest = new KeyInfoModel
            {
                ProductId = ProductId,
                Key = Key,
                LicenseServerUrl = response.RequestServerUrl,
                FieldsToReturn = response.RequestFieldsToReturn
            };
        }

        /// <summary>
        /// Creates a license key from a <see cref="RawResponse"/> object that can be obtained when calling
        /// <see cref="Key.Activate(string, int, string, string, bool, int, int)"/>.
        /// </summary>
        public static LicenseKey FromResponse(string RSAPubKey, RawResponse response)
        {
            if (response == null || response.Result == ResultType.Error)
            {
                return null;
            }

            if (response.SignedPayload != null)
            {
#if NET10_0_OR_GREATER
                if (string.IsNullOrWhiteSpace(RSAPubKey) || RSAPubKey.TrimStart().StartsWith("<", StringComparison.Ordinal))
                    return null;

                try
                {
                    return LicenseServerMlDsa.VerifySavedLicense(response, RSAPubKey, out _);
                }
                catch (Exception ex) when (ex is CryptographicException || ex is ArgumentException ||
                    ex is FormatException || ex is JsonException || ex is InvalidOperationException ||
                    ex is PlatformNotSupportedException || ex is System.IO.IOException || ex is OverflowException)
                {
                    return null;
                }
#else
                return null;
#endif
            }

            if (string.IsNullOrEmpty(response.LicenseKey) || string.IsNullOrEmpty(response.Signature))
                return null;

            try
            {
                var licenseBytes = Convert.FromBase64String(response.LicenseKey);
                var signatureBytes = Convert.FromBase64String(response.Signature);

#if NET40 || NET45 || NET46 || NET35 || NET47 || NET471 || NET48
                using (var rsa = new RSACryptoServiceProvider(2048))
                {
                    rsa.FromXmlString(RSAPubKey);
                    if (!rsa.VerifyData(licenseBytes, "SHA256", signatureBytes))
                        return null;
                }
#else
                using (var rsa = RSA.Create())
                {
                    rsa.ImportParameters(SecurityMethods.FromXMLString(RSAPubKey));
                    if (!rsa.VerifyData(licenseBytes, signatureBytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
                        return null;
                }
#endif

                var data = JsonConvert.DeserializeObject<LicenseKeyPI>(System.Text.Encoding.UTF8.GetString(licenseBytes));
                if (data == null)
                    return null;

                var license = data.ToLicenseKey();
                license.SetVerifiedResponse(response, RSAPubKey);
                return license;
            }
            catch (Exception ex) when (ex is CryptographicException || ex is ArgumentException ||
                ex is FormatException || ex is JsonException || ex is System.Xml.XmlException ||
                ex is InvalidOperationException || ex is OverflowException || ex is NotSupportedException)
            {
                return null;
            }
        }

        // Keep public equality compatible. Signature verification also covers the
        // identifiers, reseller and activation details omitted by legacy Equals.
        internal bool MatchesSignedLicense(LicenseKey current)
        {
            if (!Equals(current) || ID != current.ID || GlobalId != current.GlobalId)
                return false;

            if ((Reseller == null) != (current.Reseller == null))
                return false;

            if (Reseller != null && (Reseller.Id != current.Reseller.Id ||
                Reseller.InviteId != current.Reseller.InviteId ||
                Reseller.ResellerUserId != current.Reseller.ResellerUserId ||
                Reseller.Created != current.Reseller.Created ||
                Reseller.Name != current.Reseller.Name ||
                Reseller.Url != current.Reseller.Url ||
                Reseller.Email != current.Reseller.Email ||
                Reseller.Phone != current.Reseller.Phone ||
                Reseller.Description != current.Reseller.Description))
                return false;

            for (int i = 0; i < ActivatedMachines.Count; i++)
            {
                var signed = ActivatedMachines[i];
                var machine = current.ActivatedMachines[i];
                if (signed.FriendlyName != machine.FriendlyName || signed.FloatingExpires != machine.FloatingExpires)
                    return false;
            }

            return true;
        }

        public override bool Equals(object obj)
        {
            if ((obj == null) || !this.GetType().Equals(obj.GetType()))
            {
                return false;
            }

            var license = (LicenseKey)obj;

            if (license.AllowedMachines != AllowedMachines ||
                license.Block != Block ||
                license.Created != Created ||
                license.Expires != Expires ||
                license.F1 != F1 ||
                license.F2 != F2 ||
                license.F3 != F3 ||
                license.F4 != F4 ||
                license.F5 != F5 ||
                license.F6 != F6 ||
                license.F7 != F7 ||
                license.F8 != F8 ||
                license.Key != Key ||
                license.MaxNoOfMachines != MaxNoOfMachines ||
                license.Notes != Notes ||
                license.ProductId != ProductId ||
                license.Period != Period ||
                license.TrialActivation != TrialActivation ||
                license.SignDate != SignDate ||
                license.Signature != Signature
                )
                return false;

            if (license.ActivatedMachines?.Count != ActivatedMachines?.Count)
                return false;

            if (license.DataObjects?.Count != DataObjects?.Count)
                return false;

            if (DataObjects != null)
            {
                for (int i = 0; i < DataObjects.Count; i++)
                {
                    if ((DataObjects[i] == null && license.DataObjects[i] != null) || (DataObjects[i] != null && !DataObjects[i].Equals(license.DataObjects[i])))
                        return false;
                }
            }

            if (ActivatedMachines != null)
            {
                for (int i = 0; i < ActivatedMachines.Count; i++)
                {
                    if ((ActivatedMachines[i] == null && license.ActivatedMachines[i] != null) || (ActivatedMachines[i] != null &&  !ActivatedMachines[i].Equals(license.ActivatedMachines[i])))
                        return false;
                }
            }

            if ((Customer == null && license.Customer != null) || (Customer!= null && !Customer.Equals(license.Customer)))
                return false;

            //check other dobjs, customer and activations.
            return true;
        }

        /// <summary>
        /// Returns the number of days left for a given license (time left). This method is particularly useful 
        /// when KeyInfo is not updated regularly, because TimeLeft will not be affected (stay constant).
        /// If your implementation checks the license with the server periodically, this method should be used instead of TimeLeft.
        /// </summary>
        /// <param name="zeroIfExpired">If true, when a license has expired, zero will be returned.</param>
        /// <returns></returns>
        public int DaysLeft(bool zeroIfExpired = false)
        {
            var remaining = Expires - DateTime.UtcNow;

            int daysLeft = (int)Math.Ceiling(remaining.TotalSeconds / (3600 * 24));

            if (zeroIfExpired)
                return daysLeft < 0 ? 0 : daysLeft;
            else
                return daysLeft;

        }

        /// <summary>
        /// Creates a new <see cref="DataObject"/>.
        /// </summary>
        /// <param name="token">The access token. Read more at https://app.cryptolens.io/docs/api/v3/Auth </param>
        /// <param name="dataObject">The data object to add to the license key.</param>
        /// <remarks>Note: for more details, please see 
        /// <a href="https://app.cryptolens.io/docs/api/v3/AddDataObject">https://app.cryptolens.io/docs/api/v3/AddDataObject</a> </remarks>
        /// <returns>Returns the id of the data object (and updates the <see cref="DataObjects"/>) if successful, or -1 otherwise.</returns>
        public long AddDataObject(string token, DataObject dataObject)
        {
            var parameters = new AddDataObjectToKeyModel
            {
                IntValue = dataObject.IntValue,
                StringValue = dataObject.StringValue,
                Key = this.Key,
                Name = dataObject.Name,
                ProductId = ProductId
            };

            var result = Data.AddDataObject(token, parameters);

            if (result != null && result.Result == ResultType.Success)
            {
                dataObject.Id = result.Id;
                DataObjects.Add(dataObject);
                return dataObject.Id;
            }
            return -1;
        }

        /// <summary>
        /// This method will remove an existing data object.
        /// </summary>
        /// <param name="token">The access token. Read more at https://app.cryptolens.io/docs/api/v3/Auth </param>
        /// <remarks>Note: for more details, please see 
        /// <a href="https://app.cryptolens.io/docs/api/v3/IncrementIntValue">https://app.cryptolens.io/docs/api/v3/IncrementIntValue</a> <br/>
        /// </remarks>
        /// <returns>Returns true if successful or false otherwise.</returns>
        public bool RemoveDataObject(string token, int dataObjectId)
        {
            var parameters = new RemoveDataObjectToKeyModel
            {
                ProductId = this.ProductId,
                Key = this.Key,
                Id = dataObjectId
            };

            var result = Data.RemoveDataObject(token, parameters);

            if (result != null && result.Result == ResultType.Success)
            {
                DataObjects.Remove(DataObjects.FirstOrDefault(x => x.Id == dataObjectId));
                return true;
            }
            return false;
        }

        /// <summary>
        /// Updates this license using a token with GetKey permission. A verified response
        /// is replaced only after verifying the new response with the same public key.
        /// </summary>
        /// <returns>False if the update fails. The current license is then unchanged.</returns>
        public bool Refresh(string token)
        {
            return Refresh(token, !string.IsNullOrEmpty(Signature));
        }

        /// <summary>Updates this license using a token with GetKey permission.</summary>
        /// <param name="token">The access token.</param>
        /// <param name="sign">Request a signature for a legacy license. Verified RSA and
        /// ML-DSA responses always require a verified replacement, even when false.</param>
        /// <returns>False if the update fails. The current license is then unchanged.</returns>
        public bool Refresh(string token, bool sign)
        {
            LicenseKey updated;
            if (refreshRequest != null || RawResponse != null)
            {
                updated = GetVerifiedUpdate(token);
            }
            else
            {
                var parameters = new KeyInfoModel { ProductId = ProductId, Key = Key, Sign = sign };
                var result = SKM.V3.Methods.Key.GetKey(token, parameters);
                updated = result?.Result == ResultType.Success ? result.LicenseKey : null;
            }

            if (updated == null)
                return false;

            // Refresh replaces the license in place but leaves the original
            // KeyInfoResult holding the usage count from the previous response.
            HasBeenRefreshed = true;
            ActivatedMachines = updated.ActivatedMachines;
            AllowedMachines = updated.AllowedMachines;
            Block = updated.Block;
            Created = updated.Created;
            Customer = updated.Customer;
            DataObjects = updated.DataObjects;
            Expires = updated.Expires;
            F1 = updated.F1;
            F2 = updated.F2;
            F3 = updated.F3;
            F4 = updated.F4;
            F5 = updated.F5;
            F6 = updated.F6;
            F7 = updated.F7;
            F8 = updated.F8;
            GlobalId = updated.GlobalId;
            ID = updated.ID;
            Key = updated.Key;
            MaxNoOfMachines = updated.MaxNoOfMachines;
            Notes = updated.Notes;
            Period = updated.Period;
            ProductId = updated.ProductId;
            Signature = updated.Signature;
            SignDate = updated.SignDate;
            TrialActivation = updated.TrialActivation;
            Reseller = updated.Reseller;
            RawResponse = updated.RawResponse;
            return true;
        }

        private LicenseKey GetVerifiedUpdate(string token)
        {
            // A raw object deserialized without verification has no trusted key.
            if (refreshRequest == null || string.IsNullOrEmpty(refreshRequest.Key) ||
                refreshRequest.ProductId != ProductId ||
                !string.Equals(refreshRequest.Key, Key, StringComparison.OrdinalIgnoreCase))
                return null;

#if NET10_0_OR_GREATER
            var result = SKM.V3.Methods.Key.GetKey(token, refreshRequest, refreshPublicKey);
            return result?.Result == ResultType.Success ? result.LicenseKey : null;
#else
            // Earlier targets support RSA StringSign only.
            var response = HelperMethods.SendSignedLicenseRequest(refreshRequest, "key/getkey/", token,
                null, null, refreshRequest.LicenseServerUrl);
            if (response?.Result != ResultType.Success)
                return null;

            response.RequestServerUrl = refreshRequest.LicenseServerUrl;
            var updated = FromResponse(refreshPublicKey, response);
            if (updated == null || updated.ProductId != refreshRequest.ProductId ||
                !string.Equals(updated.Key, refreshRequest.Key, StringComparison.OrdinalIgnoreCase))
                return null;

            return updated;
#endif
        }

        /// <summary>
        /// Gets the new version of this license from SKM. Note, you need to manually assign the new value to this object, eg,
        /// by license = license.Refresh("token");
        /// </summary>
        /// <param name="token">The access token. Read more at https://app.cryptolens.io/docs/api/v3/Auth </param>
        /// <param name="feature">The feature number, eg. 1,2,...,8. </param>
        /// <returns>Returns a true if successful and false otherwise.</returns>
        /// <exception cref="ArgumentException">If the feature value is incorrect.</exception>
        public bool AddFeature(string token, int feature)
        {
            var parameters = new FeatureModel
            {
                ProductId = ProductId,
                Key = Key,
                Feature = feature

            };

            if (feature < 1 || feature > 8)
                throw new ArgumentException("Feature is out of scope (should be between 1 and 8, inclusive).");

            var result = Methods.Key.AddFeature(token, parameters);

            if (result != null && result.Result == ResultType.Success)
            {
                SetFeatureValueById(feature, true);
                return true;
            }
            return false;
        }


        private void SetFeatureValueById(int feature, bool value)
        {
            if (feature == 1)
                F1 = value;
            else if (feature == 2)
                F2 = value;
            else if (feature == 3)
                F3 = value;
            else if (feature == 4)
                F4 = value;
            else if (feature == 5)
                F5 = value;
            else if (feature == 6)
                F6 = value;
            else if (feature == 7)
                F7 = value;
            else if (feature == 8)
                F8 = value;

        }


    }
}
