using SKM.V3;

using SKM.V3.Models;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

using System.Linq;
using Newtonsoft.Json.Linq;

namespace SKM.V3.Methods
{
    /// <summary>
    /// Helper methods to ease interaction with Web API 3. These methods require .NET Framework 4.0 or 4.6.
    /// </summary>
    public static class Helpers
    {
        /// <summary>
        /// Only set this setting if you plan to target Windows only. It's only necessary in rare cases.
        /// If you have any questions, please contact support@cryptolens.io.
        /// </summary>
        public static bool WindowsOnly { get; set; }

        /// <summary>
        /// Creates a JSON dictionary of the type <see cref="MachineInfo"/>, which contains OSVersion, OSName and Is64Bit (not available in NET 3.5).
        /// </summary>
        /// <returns>A string representation of the JSON dictionary.</returns>
        public static string GetOSStats()
        {
            var machineInfo = new MachineInfo { OSVersion = Environment.OSVersion.Version.ToString(), OSName = GetPlatform().ToString() };

#if !NET35
            machineInfo.Is64Bit = Environment.Is64BitOperatingSystem;
#endif

            return Newtonsoft.Json.JsonConvert.SerializeObject(machineInfo);
        }


        /// <summary>
        /// Computes the MAC address, which can be used as a way to identify a machine uniquely.
        /// </summary>
        public static string GetMACAddress()
        {
            return (from nic in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
                    where nic.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up
                    select nic.GetPhysicalAddress().ToString()).FirstOrDefault();
        }

        /// <summary>
        /// Checks if the result obtained from an API call is successful.
        /// </summary>
        public static bool IsSuccessful(BasicResult result)
        {
            return result != null && result.Result == ResultType.Success;
        }


        /// <summary>
        /// This method verifies the username and password with the information in the LicenseKey object.
        /// It provides a way to activate a license on a per user rather than per machine basis. To compute the password,
        /// the <see cref="Helpers.ComputePasswordHash(string)"/> is used.
        /// A tutorial on how everything can be set up is available here:
        /// https://help.cryptolens.io/licensing-models/user-based-activations
        /// </summary>
        public static bool VerifyPassword(LicenseKey license, string username, string password)
        {
            if (license == null || license.ActivatedMachines == null || license.ActivatedMachines.Count == 0)
            {
                return false;
            }

            var activation = license.ActivatedMachines.Find(x => x.FriendlyName == username);

            string[] passwordsalt;

            try
            {
                passwordsalt = Newtonsoft.Json.JsonConvert.DeserializeObject<string[]>(new UTF8Encoding().GetString(Convert.FromBase64String(activation.Mid)));
            } catch (Exception ex) { return false; }

            byte[] decodedSalt = Convert.FromBase64String(passwordsalt[0]);
            //byte[] decodedPassword = Convert.FromBase64String(passwordsalt[1]);

            return ComputePasswordHash(password, decodedSalt) == activation.Mid;
        }

        /// <summary>
        /// Computes a string hash of a password using PBKDF2. Note, in comparison to using hash
        /// algorithms such as SHA256, the algorithm used in this method slows down the computation on
        /// purpose, to make sure it is harder to guess the original password.
        /// </summary>
        public static string ComputePasswordHash(string password)
        {
            return ComputePasswordHash(password, null);
        }

        /// <summary>
        /// Computes a string hash of a password using PBKDF2. Note, in comparison to using hash
        /// algorithms such as SHA256, the algorithm used in this method slows down the computation on
        /// purpose, to make sure it is harder to guess the original password.
        /// </summary>
        public static string ComputePasswordHash(string password, byte[] salt = null)
        {
            // computes a 256 bit password hash with a salt of the same size using PBKDF2.
            Rfc2898DeriveBytes rfc2898;

            if (salt == null)
            {
                rfc2898 = new Rfc2898DeriveBytes(password, 32) { IterationCount = 0xc350 };
            }
            else
            {
                rfc2898 = new Rfc2898DeriveBytes(password, salt) { IterationCount = 0xc350 };
            }

            var saltUsed = Convert.ToBase64String(rfc2898.Salt);
            var passwordHash = Convert.ToBase64String(rfc2898.GetBytes(32));

            return Convert.ToBase64String(new UTF8Encoding().GetBytes(Newtonsoft.Json.JsonConvert.SerializeObject(new string[] { saltUsed, passwordHash })));
        }


        /// <summary>
        /// Computes the method of the entry assembly. This method is intended to be
        /// called from an SDK that you want to protect. The "Entry Assembly" is the
        /// first assembly that leads to a method being called in your SDK. <br></br>
        /// 
        /// Normally, if a customer uses your SDK in an assembly A, this method will
        /// compute the hash/fingerprint of that assembly. If they have developed two
        /// assemblies, where the A uses B and B uses your SDK (which calls this method),
        /// i.e. A -> B -> SDK, then the hash is computed of the first assembly, i.e. A.
        /// </summary>
        /// <returns>An AssemblySignature or null if the file cannot be found and/or cannot be read.</returns>
        public static AssemblySignature GetAssemblyHash()
        {
            return GetAssemblyHash(null);
        }

        /// <summary>
        /// Computes the method of the entry assembly. This method is intended to be
        /// called from an SDK that you want to protect. The "Entry Assembly" is the
        /// first assembly that leads to a method being called in your SDK.<br></br>
        /// 
        /// Normally, if a customer uses your SDK in an assembly A, this method will
        /// compute the hash/fingerprint of that assembly. If they have developed two
        /// assemblies, where the A uses B and B uses your SDK (which calls this method),
        /// i.e. A -> B -> SDK, then the hash is computed of the first assembly, i.e. A.
        /// </summary>
        /// <param name="path">Allows you to specify a custom path of the assembly to sign.
        /// If null, the default assembly will be signed, as described in the summary.</param>
        /// <returns>An AssemblySignature or null if the file cannot be found and/or cannot be read.</returns>
        public static AssemblySignature GetAssemblyHash(string path)
        {
            SHA512 sha = SHA512.Create();

            var sig = "";

            if (path == null)
            {
                var assembly = Assembly.GetEntryAssembly();

                path = assembly.Location;
            }

            if (!File.Exists(path))
            {
                return null;
            }

            try
            {
                using (var stream = File.OpenRead(path))
                {
                    sig = Convert.ToBase64String(sha.ComputeHash(stream));
                }
            }
            catch (Exception ex)
            {
                return null;
            }

            return new AssemblySignature { Path = path, Signature = sig };
        }

        /// <summary>
        /// Verifies that the certificate of the software using the SDK is valid. This method
        /// will use <see cref="GetAssemblyHash"/> to compute the hash of the assembly. The
        /// entry assembly will be verified, in other words, the assembly that initiated the
        /// call first.
        /// </summary>
        /// <param name="RSAPubKey">Your RSA Public Key, which can be found here:
        /// https://app.cryptolens.io/docs/api/v3/QuickStart</param>
        /// <returns>License Key object if the certificate is valid and null otherwise.</returns>
        public static LicenseKey VerifySDKLicenseCertificate(string RSAPubKey)
        {
            return VerifySDKLicenseCertificate(RSAPubKey, null, null);
        }

        /// <summary>
        /// Verifies that the certificate of the software using the SDK is valid. This method
        /// will use <see cref="GetAssemblyHash"/> to compute the hash of the assembly. The
        /// entry assembly will be verified, in other words, the assembly that initiated the
        /// call first.
        /// </summary>
        /// <param name="RSAPubKey">Your RSA Public Key, which can be found here:
        /// https://app.cryptolens.io/docs/api/v3/QuickStart</param>
        /// <param name="certificate">The name of the certificate. Do not add .skm extension, it will be added automatically.</param>
        /// <param name="path">The path to the certificate and the assembly, whose hash is signed.
        /// Note, they need to be in the same folder.</param>
        /// <returns>License Key object if the certificate is valid and null otherwise.</returns>
        public static LicenseKey VerifySDKLicenseCertificate(string RSAPubKey, string certificate, string path)
        {
            var assembly = Assembly.GetEntryAssembly();
            if (path == null)
            {
                path = assembly.Location;
            }

            var dir = Path.GetDirectoryName(path);

            if (certificate == null)
            {
                certificate = Path.GetFileName(path);
            }

            var certpath = Path.Combine(dir, certificate) + ".skm";

            var license = new LicenseKey().LoadFromFile(certpath, RSAPubKey);

            if (license == null)
                return null;

            if (license.DataObjects == null || license.DataObjects.Count == 0)
                return null;

            string assemblyHash = "";
            foreach (var dObj in license.DataObjects)
            {
                if (dObj.Name == "cryptolens_assemblyhash")
                {
                    assemblyHash = dObj.StringValue;
                    break;
                }
            }

            if (GetAssemblyHash(path).Signature != assemblyHash)
            {
                return null;
            }

            return license;
        }

        public enum OSType {
            Undefined = 0,
            Windows = 1,
            Unix = 2,
            Linux = 3,
            Mac = 4

        }

        public static OSType GetPlatform()
        {
#if (NETSTANDARD2_0 || NET471 || NET48 || NET10_0_OR_GREATER)
            if (System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Linux))
            {
                return OSType.Linux;
            }
            else if (System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.OSX))
            {
                return OSType.Mac;
            }
            else if (System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows))
            {
                return OSType.Windows;
            }
            else
            {
                return OSType.Undefined;
            }

#else
            int p = (int)Environment.OSVersion.Platform;
            if ((p == 4) || (p == 6) || (p == 128))
            {
                return OSType.Unix;
            }
            else
            {
                return OSType.Windows;
            }
#endif
        }

#if SYSTEM_MANAGEMENT
        /// <summary>
        /// This method can help to detect if the application is running inside a virtual machine. It has been
        /// tested in Microsoft Hyper-V. Support for other VM applications is coming soon.
        /// </summary>
        /// <returns></returns>
        [SecuritySafeCritical]
        public static bool IsVM()
        {
            bool result = false;
            Thread thread = new Thread(() =>
            {
                result = vmCheckHelper();
            });

            thread.Start();
            thread.Join();

            return result;
        }

        [SecuritySafeCritical]
        private static bool vmCheckHelper()
        {
            var result = false;

            var searcher = new System.Management.ManagementObjectSearcher("select * from Win32_BaseBoard");

            foreach (System.Management.ManagementObject share in searcher.Get())
            {
                // more info: https://docs.microsoft.com/en-us/windows/win32/cimwin32prov/win32-baseboard
                var manufacturer = share.GetPropertyValue("Manufacturer").ToString().ToLower();
                var product = share.GetPropertyValue("Product").ToString().ToLower();

                if (manufacturer == null || product == null)
                {
                    //return true;
                    result = true;
                }

                if ((manufacturer.Contains("microsoft") && product.Contains("virtual")) || manufacturer.Contains("none") || manufacturer.Contains("virtual")
                    || manufacturer.Contains("vmware") || product.Contains("440BX Desktop Reference Platform".ToLower()))
                {
                    result = true;
                }

                if (product.Contains("virtual"))
                {
                    result = true;
                }
            }

            return result;
        }
#endif

        private static string ExecCommand(string fileName, string args, out string error, int v = 1)
        {
            if (v == 1 || v == 10)
            {
                var proc = new Process
                {
                    StartInfo = new ProcessStartInfo
                    {
                        FileName = fileName,
                        Arguments = args,
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        CreateNoWindow = true,
                        RedirectStandardError = true,
                    }
                };
                proc.Start();

                StringBuilder sb = new StringBuilder();
                while (!proc.StandardOutput.EndOfStream)
                {
                    string line = proc.StandardOutput.ReadLine();
                    sb.Append(line);
                }

                error = proc.StandardError.ReadToEnd();
                return sb.ToString();
            }
            else if (v == 2)
            {
                var proc = new Process
                {
                    StartInfo = new ProcessStartInfo
                    {
                        FileName = fileName,
                        Arguments = args,
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        CreateNoWindow = true,
                        StandardOutputEncoding = Encoding.UTF8,
                        RedirectStandardError = true,
                    }
                };

                proc.Start();

                proc.WaitForExit();

                var rawOutput = proc.StandardOutput.ReadToEnd();
                error = proc.StandardError.ReadToEnd();

                return rawOutput.Trim();
            }
            else
            {
                throw new ArgumentException("Version can either be 1, 2 or 10.");
            }

        }

        /// <summary>
        /// Computes a platform independent machine code that works on
        /// Windows, Linux and Mac and does not require System.Management.
        /// 
        /// Note: On Linux, sudo access is necessary.
        /// </summary>
        public static string GetMachineCodePI()
        {
            return GetMachineCode(platformIndependent: true);
        }

        /// <summary>
        /// Computes a platform independent machine code that works on
        /// Windows, Linux and Mac and does not require System.Management.
        /// 
        /// Note: On Linux, sudo access is necessary.
        /// 
        /// If version is set to 2, you can get the machine code as in the Python client,
        /// assuming similar settings are used. You can read more about it here:
        /// https://help.cryptolens.io/faq/index#machine-code-generation
        /// </summary>
        public static string GetMachineCodePI(int v = 1)
        {
            return GetMachineCode(platformIndependent: true, v);
        }


#if SYSTEM_MANAGEMENT

        /// <summary>
        /// An alternative way to compute the machine code by relying on the Hardisk Id (assigned by the manufacturer).
        /// This is different from Volume Id. Please note: although based on our testing, it should run without admin
        /// access, this might not be the case on some machines. Furthermore, this method is specific to Windows and cannot
        /// be used on other platforms.
        /// </summary>
        /// <returns></returns>
        [SecuritySafeCritical]
        public static string GetHardiskId()
        {
            // Create a new ManagementObjectSearcher object, which will issue a 
            // WMI query to get information about all the hard disk drives.
            var searcher = new System.Management.ManagementObjectSearcher("SELECT * FROM Win32_DiskDrive");

            string model = "";
            string serialnumber = "";
            // Loop over each object that our WMI query returned, and print out some information.
            foreach (System.Management.ManagementObject wmi_HD in searcher.Get())
            {
                // Model
                model= wmi_HD["Model"].ToString();

                // Serial Number
                serialnumber =  wmi_HD["SerialNumber"].ToString();
            }


            return model + serialnumber;
        }

    #endif


    /// <summary>
    /// Returns the machine code of the current device with SHA-256 as the hash function.
    /// This method works differently depending on the binaries that you use. By default,
    /// machine code is computed using COM, which requires System.Management. This is only
    /// supported on Windows, it's better to set platformIndependent=true. If you use a version
    /// of library without System.Management, the platform independent machine code will be
    /// computed by default.
    /// 
    /// The supported platforms are Windows, Mac and Linux. Note, sudo access is required if
    /// Linux is used.
    /// 
    /// In newer projects, we recommend to always set platformIndependent=true or use 
    /// <see cref="GetMachineCodePI"/>.
    /// 
    /// If version is set to 2, you can get the machine code as in the Python client,
    /// assuming similar settings are used. You can read more about it here:
    /// https://help.cryptolens.io/faq/index#machine-code-generation
    /// </summary>
#if SYSTEM_MANAGEMENT
    [Obsolete]
#endif
        [SecuritySafeCritical]
        public static string GetMachineCode(bool platformIndependent = false, int v = 1/*bool includeProcessId = false*/)
        {
            int p = 0;
            OSType os = OSType.Windows;

            if (!WindowsOnly)
            {
                p = (int)Environment.OSVersion.Platform;
                os = GetPlatform();
            }

#if !SYSTEM_MANAGEMENT
            platformIndependent = true;       
#endif
            if (os == OSType.Unix ||os == OSType.Linux || os == OSType.Mac)
            {
                //unix

                string error = "";

                if (os == OSType.Mac)
                {
                    var machineCodeSeed = ExecCommand("/bin/bash", "system_profiler SPHardwareDataType | awk '/UUID/ { print $3; }'", out error);

                    if (string.IsNullOrEmpty(machineCodeSeed) || !string.IsNullOrEmpty(error))
                    {
                        return null;
                        //throw new Exception("Machine Code could not be computed. Error message: " + error);
                    }

                    return SKGL.SKM.getSHA256(machineCodeSeed);
                }
                else if (os == OSType.Linux)
                {
                    // requires sudo
                    return linuxMachineCodeHelper();
                }

                // we can't tell what it is yet.

                var systemProfiler = ExecCommand("/bin/bash", "system_profiler SPHardwareDataType | awk '/UUID/ { print $3; }'", out error);

                if (string.IsNullOrEmpty(error) || !string.IsNullOrEmpty(systemProfiler))
                {
                    // system_profiler is Mac specific, so if cannot find it, it must be Linux.
                    return linuxMachineCodeHelper();
                }
                else
                {
                    return SKGL.SKM.getSHA256(systemProfiler);
                }

            }
            else
            {
                // not unix --> windows
                string error = "";

                if (platformIndependent)
                {
                    if (v == 2)
                    {
                        return GetWindowsMachineCodeV2(
                            () =>
                            {
                                string commandError;
                                var machineCodeSeed = ExecCommand(
                                    "cmd.exe",
                                    "/c powershell.exe -Command \"(Get-CimInstance -Class Win32_ComputerSystemProduct).UUID\"",
                                    out commandError,
                                    v);

                                return string.IsNullOrEmpty(commandError) ? machineCodeSeed : null;
                            },
                            () => ReadRegistryValue(
                                "HKEY_LOCAL_MACHINE",
                                @"SOFTWARE\Microsoft\Cryptography",
                                "MachineGuid"));
                    }
                    else if (v==10)
                    {
                        var machineCodeSeed = ExecCommand("cmd.exe", "/c powershell.exe -Command \"(Get-CimInstance -Class Win32_ComputerSystemProduct).UUID\"", out error, v);
                        machineCodeSeed = "UUID                                  " + machineCodeSeed + "  ";
                        if (string.IsNullOrEmpty(machineCodeSeed) || !string.IsNullOrEmpty(error))
                        {
                            return null;
                            //throw new Exception("Machine Code could not be computed. Error message: " + error);
                        }

                        return SKGL.SKM.getSHA256(machineCodeSeed, v=1);
                    }
                    else
                    {
                        var machineCodeSeed = ExecCommand("cmd.exe", "/C wmic csproduct get uuid", out error, v);

                        if (string.IsNullOrEmpty(machineCodeSeed) || !string.IsNullOrEmpty(error))
                        {
                            return null;
                            //throw new Exception("Machine Code could not be computed. Error message: " + error);
                        }

                        return SKGL.SKM.getSHA256(machineCodeSeed, v);
                    }
                }
                else
                {
                    string result = null;

                    Thread thread = new Thread(() =>
                    {
                        result = SKGL.SKM.getMachineCode(SKGL.SKM.getSHA256);
                    });

                    thread.Start();
                    thread.Join();

                    return result;
                }

            }
        }

        internal static string GetWindowsMachineCodeV2(Func<string> getUuid, Func<string> getMachineGuid)
        {
            string machineCodeSeed = null;

            try
            {
                machineCodeSeed = getUuid();
            }
            catch (Win32Exception)
            {
                // Process creation can be denied by AppLocker or Software Restriction Policies.
            }
            catch (SecurityException)
            {
                // Treat permission failures as an unavailable UUID source.
            }

            if (!string.IsNullOrEmpty(machineCodeSeed))
            {
                return SKGL.SKM.getSHA256(machineCodeSeed, 2);
            }

            var machineGuid = getMachineGuid();
            if (!string.IsNullOrEmpty(machineGuid))
            {
                return SKGL.SKM.getSHA256(machineGuid, 2);
            }

            return null;
        }
        private static string ReadRegistryValue(string hive, string subKey, string valueName)
        {
            Microsoft.Win32.RegistryKey baseKey = null;

            try
            {

                // Determine the registry hive to open
                switch (hive.ToUpperInvariant())
                {
                    case "HKEY_LOCAL_MACHINE":
#if !NET35
    bool is64Bit = Environment.Is64BitOperatingSystem;
                         baseKey = is64Bit
                    ? Microsoft.Win32.RegistryKey.OpenBaseKey(
                        Microsoft.Win32.RegistryHive.LocalMachine,
                        Microsoft.Win32.RegistryView.Registry64)
                    : Microsoft.Win32.Registry.LocalMachine;
#else
                        baseKey = Microsoft.Win32.Registry.LocalMachine;
#endif
                        break;
                    case "HKEY_CURRENT_USER":
                        baseKey = Microsoft.Win32.Registry.CurrentUser;
                        break;
                    case "HKEY_CLASSES_ROOT":
                        baseKey = Microsoft.Win32.Registry.ClassesRoot;
                        break;
                    case "HKEY_USERS":
                        baseKey = Microsoft.Win32.Registry.Users;
                        break;
                    case "HKEY_CURRENT_CONFIG":
                        baseKey = Microsoft.Win32.Registry.CurrentConfig;
                        break;
                    default:
                        throw new ArgumentException("Unsupported registry hive: " + hive);
                }

                // Open the registry key and read the value
                using (var key = baseKey.OpenSubKey(subKey))
                {
                    return key?.GetValue(valueName)?.ToString();
                }
            }
            catch (Exception ex)
            {
                // Log or handle exceptions as needed
                return null;
                //throw new Exception("Machine Code could not be computed. Error message: " + ex.Message);
            }
        }
        private static string linuxMachineCodeHelper()
        {
            bool isRPI = false;

            string error = "";

            var piModel = ExecCommand("cat", "/proc/device-tree/model", out error);
            isRPI = piModel.ToLower().Contains("raspberry pi");

            if (isRPI)
            {
                var str = ExecCommand("cat", "/proc/cpuinfo", out error);

                str = str.Trim().Replace(" ", "").Replace("\t", "");
                var serial = str.Substring(str.IndexOf("Serial:") + 7, 16);

                return $"RPI_{SKGL.SKM.getSHA256(serial)}";
            }
            else
            {
                return SKGL.SKM.getSHA256(ExecCommand("findmnt", "--output=UUID --noheadings --target=/boot", out error));
            }
        }

        /// <summary>
        /// Checks if the current license key is on the correct device with SHA-256 as the hash function.
        /// </summary>
        /// <param name="licenseKey">The license key object.</param>
        /// <param name="isFloatingLicense">If this is a floating license, this parameter has to be set to true.
        /// You can enable floating licenses by setting <see cref="V3.Models.ActivateModel.FloatingTimeInterval"/>
        /// to a value greater than 0.</param>
        /// <param name="allowOverdraft">If floating licensing is enabled with overdraft, this parameter should be set to true.
        /// You can enable overdraft by setting <see cref="ActivateModel.MaxOverdraft"/> to a value greater than 0.
        ///</param>
        ///<param name="v">If version is set to 2, you can get the machine code as in the Python client,
        ///assuming similar settings are used. You can read more about it here: 
        ///https://help.cryptolens.io/faq/index#machine-code-generation</param>
        /// <returns></returns>
        public static bool IsOnRightMachinePI(LicenseKey licenseKey, bool isFloatingLicense = false, bool allowOverdraft = false, int v = 1)
        {
            return licenseKey.IsOnRightMachine(GetMachineCodePI(v), isFloatingLicense, allowOverdraft).IsValid();
        }


        /// <summary>
        /// Checks if the current license key is on the correct device with SHA-256 as the hash function.
        /// </summary>
        /// <param name="licenseKey">The license key object.</param>
        /// <param name="isFloatingLicense">If this is a floating license, this parameter has to be set to true.
        /// You can enable floating licenses by setting <see cref="V3.Models.ActivateModel.FloatingTimeInterval"/>
        /// to a value greater than 0.</param>
        /// <param name="allowOverdraft">If floating licensing is enabled with overdraft, this parameter should be set to true.
        /// You can enable overdraft by setting <see cref="ActivateModel.MaxOverdraft"/> to a value greater than 0.
        ///</param>
        /// <param name="platformIndependent">Allows you to specify if you want to use the old machine code method that is based on COM and requires
        /// System.Management or use the new platform independent method, i.e. <see cref="GetMachineCodePI"/>.
        /// </param>
        /// <returns></returns>

        [SecuritySafeCritical]
        public static bool IsOnRightMachine(LicenseKey licenseKey, bool isFloatingLicense = false, bool allowOverdraft = false, bool platformIndependent = false)
        {
#if !SYSTEM_MANAGEMENT
            platformIndependent = true;
#endif

            if (platformIndependent)
            {
                return licenseKey.IsOnRightMachine(GetMachineCodePI(), isFloatingLicense, allowOverdraft).IsValid();
            }
            else
            {
                return licenseKey.IsOnRightMachine(SKGL.SKM.getSHA256, isFloatingLicense, allowOverdraft).IsValid();
            }
        }

        /// <summary>
        /// Checks if the current license key is on the correct device with SHA-256 as the hash function.
        /// </summary>
        /// <param name="licenseKey">The license key object.</param>
        /// <param name="machineCode">A unique identifier of the machine.</param>
        /// <param name="isFloatingLicense">If this is a floating license, this parameter has to be set to true.
        /// You can enable floating licenses by setting <see cref="V3.Models.ActivateModel.FloatingTimeInterval"/>
        /// to a value greater than 0.</param>
        /// <param name="allowOverdraft">If floating licensing is enabled with overdraft, this parameter should be set to true.
        /// You can enable overdraft by setting <see cref="ActivateModel.MaxOverdraft"/> to a value greater than 0.
        ///</param>
        /// <returns></returns>
        public static bool IsOnRightMachine(LicenseKey licenseKey, string machineCode, bool isFloatingLicense = false, bool allowOverdraft = false)
        {
            return licenseKey.IsOnRightMachine(machineCode, isFloatingLicense, allowOverdraft).IsValid();
        }

        /// <summary>Returns the number of used, available and overdraft devices.</summary>
        /// <exception cref="ArgumentException">The request failed, the machine limit is not positive, or usage is unavailable or stale after a refresh.</exception>
        public static FloatingLicenseInformation GetFloatingLicenseInformation(ActivateModel activationModel, KeyInfoResult activationResult)
        {
            if (!TryGetFloatingLicenseInformation(activationModel, activationResult, out var information))
                throw new ArgumentException("Floating license information requires a positive machine limit and a usage count from the same successful response.");

            return information;
        }

        /// <summary>Returns false and sets information to null unless the same successful response supplies a positive machine limit and a known usage count.</summary>
        /// <remarks>After a successful <see cref="LicenseKey.Refresh(string)"/>, use a new GetKey result with metadata and the same floating interval.</remarks>
        public static bool TryGetFloatingLicenseInformation(ActivateModel activationModel, KeyInfoResult activationResult,
            out FloatingLicenseInformation information)
        {
            information = null;
            if (activationModel == null || activationResult?.Result != ResultType.Success ||
                activationResult.LicenseKey == null || activationResult.Metadata == null ||
                activationResult.LicenseKey.HasBeenRefreshed)
                return false;

            return TryGetFloatingLicenseInformation(activationModel.MaxOverdraft,
                activationResult.LicenseKey.MaxNoOfMachines, activationResult.Metadata.UsedFloatingMachines, out information);
        }

        /// <summary>Returns the number of used, available and overdraft devices.</summary>
        /// <exception cref="ArgumentException">The machine limit is not positive or usage is unavailable.</exception>
        public static FloatingLicenseInformation GetFloatingLicenseInformation(int MaxOverdraft, int MaxNoOfMachines, int UsedFloatingMachines)
        {
            if (!TryGetFloatingLicenseInformation(MaxOverdraft, MaxNoOfMachines, UsedFloatingMachines, out var information))
                throw new ArgumentException("Floating license information requires a positive machine limit and a usage count.");

            return information;
        }

        /// <summary>Returns false and sets information to null if the machine limit is not positive or usage is unavailable.</summary>
        public static bool TryGetFloatingLicenseInformation(int maxOverdraft, int maxNoOfMachines, int usedFloatingMachines,
            out FloatingLicenseInformation information)
        {
            information = null;
            // A zero limit can mean unlimited devices or a limit hidden in an RSA response.
            if (maxNoOfMachines <= 0 || usedFloatingMachines < 0)
                return false;

            information = new FloatingLicenseInformation
            {
                AvailableDevices = maxNoOfMachines + maxOverdraft - usedFloatingMachines,
                UsedDevices = usedFloatingMachines,
                OverdraftDevices = System.Math.Max(0, usedFloatingMachines - maxNoOfMachines)
            };
            return true;
        }

        /// <summary>
        /// Checks so that a certain Feature is enabled (i.e. it's set to TRUE).
        /// </summary>
        /// <param name="featureNumber">The feature number, eg. feature1, feature 2, etc. FeatureNumber can be 1,2,...,8.</param>
        /// <returns>A key information object if the condition is satisfied. Null otherwise.</returns>
        public static bool HasFeature(LicenseKey licenseKey, int featureNumber)
        {
            if (licenseKey != null && featureNumber <= 8
                                       && featureNumber >= 1
                                       && GetFeatureByNumber(licenseKey, featureNumber))
            {
                return true;
            }
            return false;
        }

        internal static bool GetFeatureByNumber(this LicenseKey licenseKey, int i)
        {
            switch (i)
            {
                case 1:
                    return licenseKey.F1;
                case 2:
                    return licenseKey.F2;
                case 3:
                    return licenseKey.F3;
                case 4:
                    return licenseKey.F4;
                case 5:
                    return licenseKey.F5;
                case 6:
                    return licenseKey.F6;
                case 7:
                    return licenseKey.F7;
                case 8:
                    return licenseKey.F8;
                default:
                    return false;
            }
        }

        /// <summary>
        /// <p>Uses a special data object associated with the license key to determine if a certain feature exists (instead of the 8 feature flags).</p>
        /// <p><strong>Formatting: </strong> The name of the data object should be 'cryptolens_features' and it should be structured as a JSON array.</p>
        /// <p>For example,</p> <pre>["f1", "f2"]</pre><p>means f1 and f2 are true. You can also have feature bundling, eg. </p> <pre>["f1", ["f2",["voice","image"]]]</pre>
        /// <p>which means that f1 and f2 are true, as well as f2.voice and f2.image. You can set any depth, eg. you can have</p>
        /// <pre>["f1", ["f2",[["voice",["all"]], "image"]]]</pre> <p>means f2.voice.all is true as well as f2.voice and f2.
        /// The dots symbol is used to specify the "sub-features". </p>
        /// <p>Read more here: https://help.cryptolens.io/web-interface/feature-templates </p>
        /// </summary>
        /// <param name="licenseKey">The license key</param>
        /// <param name="featureName">For example, "f2.voice.all".</param>
        public static bool HasFeature(LicenseKey licenseKey, string featureName)
        {
            // based on https://github.com/Cryptolens/cryptolens-java/blob/master/src/main/java/io/cryptolens/methods/Helpers.java#L219

            if (licenseKey.DataObjects == null)
            {
                return false;
            }

            var features = licenseKey.DataObjects.FirstOrDefault(x => x.Name == "cryptolens_features")?.StringValue;

            if(features == null)
            {
                // data object not found.
                return false;
            }

            var array =  Newtonsoft.Json.JsonConvert.DeserializeObject<JToken>(features);

            var featurePath = featureName.Split('.');

            bool found = false;
            for (int i = 0; i < featurePath.Length; i++)
            {
                found = false;
                int index = -1;

                for (int j = 0; j < ((JArray)array).Count; j++)
                {
                    if (!(array[j].Type == JTokenType.Array) && array[j].ToString().Equals(featurePath[i]))
                    {
                        found = true;
                        break;
                    }
                    else if (array[j].Type == JTokenType.Array  &&  ((JArray)array[j])[0].ToString().Equals(featurePath[i]))
                    {
                        found = true;
                        index = j;
                        break;
                    }
                }

                if (!found)
                {
                    return false;
                }

                if(i+1 < featurePath.Length && index != -1)
                {
                    array = ((JArray)array[index])[1];
                }
            }

            if (!found)
            {
                return false;
            }

            return true;

        }

    }

    public class FloatingLicenseInformation
    {
        /// <summary>
        /// The total number of floating devices.
        /// </summary>
        public int UsedDevices { get; set; }
        /// <summary>
        /// The number of available floating devices (taking into account potential overdraft).
        /// </summary>
        public int AvailableDevices { get; set; }
        /// <summary>
        /// The number of devices that exceed the MaxNoOfMachines.
        /// </summary>
        public int OverdraftDevices { get; set; }

    }
}
