# Cryptolens Licensing for .NET

This API serves as a layer that simplifies communication with Cryptolens Web API 2 and 3 (https://app.cryptolens.io/docs/api).

> You can access the documentation of the library at https://help.cryptolens.io/api/dotnet/.

Please check out our guide on common errors during integration: https://help.cryptolens.io/faq/index#troubleshooting-api-errors

## Getting started

### Install Nuget package

In Visual Studio package manager
```
PM> Install-Package Cryptolens.Licensing
```

Using dotnet CLI
```
dotnet add package Cryptolens.Licensing
```

**If you are targeting Mac, Linux or Unity/Mono, we recommend to use the cross platform version of that package.**

In Visual Studio package manager
```
PM> Install-Package Cryptolens.Licensing.CrossPlatform
```

Using dotnet CLI
```
dotnet add package Cryptolens.Licensing.CrossPlatform
```

### Example code
* [Key verification](https://help.cryptolens.io/examples/key-verification)
* [Offline verification](https://help.cryptolens.io/examples/offline-verification)

### Recommended articles

* [Unity 3D / Mono](https://help.cryptolens.io/getting-started/unity)
* [AutoCAD](https://cryptolens.io/2019/01/autocad-plugin-software-licensing/)
* [Rhinoceros / Grasshoper](https://cryptolens.io/2019/01/protecting-rhinoceros-plugins-with-software-licensing/)
* [Excel / Office Addins](https://help.cryptolens.io/getting-started/excel)

## Compatibility

To get access to all of the featues in the library, .NET Framework 4.6 or above has to be used. We have summarized the functionality that is included in each framework. Note, .NET Standard means the library can run on multiple platforms (eg. .NET Core), based on the following [document](https://docs.microsoft.com/en-us/dotnet/standard/net-standard).

* **.NET Framework 4.0** - Verifying metadata signatures is not supported.
* **.NET Framework 4.6** - All features supported.
* **.NET Standard 2.0** - Computing machine codes is not supported. You can still use the available hash functions to compute a machine code, assuming you can collect machine specific information.
* **Unity/Linux/Mac** - You need to use the packages in the "Without System.Management" folder on the release page. You can find more info [here](https://help.cryptolens.io/getting-started/unity). 

Cryptolens.Licensing library does also work on Mono (eg. when running on Linux or Unity), however you need to use a special build that does not include System.Management. You can either install it through [NuGet](https://www.nuget.org/packages/Cryptolens.Licensing.CrossPlatform/), download [pre-compiled binaries](https://github.com/Cryptolens/cryptolens-dotnet/releases) (you need to use the library with the name `Cryptolens.Licensing.CrossPlatform`) or compile it yourself using the instructions below.

## Compiling without System.Management (Linux, Unity, Mono)
The easiest way to get the platform independent library is by either installing it through [NuGet](https://www.nuget.org/packages/Cryptolens.Licensing.CrossPlatform/) or downloading [pre-compiled binaries](https://github.com/Cryptolens/cryptolens-dotnet/releases) (the ones that are called `Cryptolens.Licensing.CrossPlatform.dll`). In this section, we describe how to compile it yourself:

To compile without System.Management, open `Cryptolens.Licensing.csproj` and remove the `<DefineConstants>SYSTEM_MANAGEMENT</DefineConstants>` below inside the `<PropertyGroup>` tag, i.e.

```
<PropertyGroup>
    ...

    <DefineConstants>SYSTEM_MANAGEMENT</DefineConstants>   <-- remove this
</PropertyGroup>
```

> Make sure there are no other `DefineConstants` definitions later in the file, as these will override the value.

## Other settings

### Web API 3 error handling

Starting with version 4.0.54, built-in Web API 3 methods return a non-null typed result with `Result = ResultType.Error` when the SDK handles a transport, JSON deserialization, or other local request failure. Always inspect `Result` before treating a non-null response as successful. To remain compatible with older SDK versions, keep both checks:

```cs
if (result == null || result.Result == ResultType.Error)
{
    Console.WriteLine(result == null ? "The request failed." : result.Message);
    return;
}
```

The public low-level `HelperMethods.SendRequestToWebAPI3<T>` signature remains unchanged. Calls whose `T` derives from `BasicResult` and has a public parameterless constructor receive the same typed diagnostic errors as built-in methods. Other custom result contracts retain the legacy `default(T)` behavior for handled failures.

### Trimming and Native AOT

The SDK is not compatible with trimming or Native AOT. Disable both settings in the final evaluated application project or publish profile:

```xml
<PropertyGroup>
  <PublishAot>false</PublishAot>
  <PublishTrimmed>false</PublishTrimmed>
</PropertyGroup>
```

Version 4.0.54 and later emit warning `CRYPTOLENS001` before publish when either setting is enabled. If you have reviewed and accepted the risk, suppress only this package warning with:

```xml
<PropertyGroup>
  <CryptolensSuppressTrimAotWarning>true</CryptolensSuppressTrimAotWarning>
</PropertyGroup>
```

`PublishReadyToRun` can remain enabled and does not trigger the warning.

### Issues with Newtonsoft.Json on .NET 4.8
Some customers have reported an error with the right version of Newtonsoft.Json not being found. It seems to be localized to those that target .NET Framework 4.8, and the following error is shown:

```
System.IO.FileLoadException: Could not load file or assembly 'Newtonsoft.Json, Version=11.0.0.0, Culture=neutral, PublicKeyToken=30ad4fe6b2a6aeed' or one of its dependencies. The located assembly's manifest definition does not match the assembly reference.
```

The error is thrown when a wrong version of Newtonsoft.Json is installed in the same project as Cryptolens.Licensing library. To fix this, you need to make sure that Newtonsoft.Json is uninstalled completely and then re-install Cryptolens.Licensing.

### Issue with activation even if api.cryptolens.io is accessible in the browser

If your clients are able to visit `app.cryptolens.io` and `api.cryptolens.io` in Microsoft Edge but unable to activate the application, the issue could be both that they are using a proxy, connect to Active directory or that their IT department has blocked TLS of certain versions.

To fix these issues, we recommend to:

1. Update to the latest version of the SDK.
2. If you run a version of .NET Framework prior to .NET Framework 4.7, we recommend to manually specify which TLS should be used. Before any call to the API (for instance, Key.Activate performs an API call), we recommend to add the following line:

```cs
System.Net.ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12
```

Ideally, you should try to pick the highest available TLS version, but it is important to also test that such TLS version is supported in the .NET Framework vesion that you use.

If possible, the best approach is to run the latest version of .NET Framework. If that is not possible, please use at least .NET Framework 4.7. In other cases, the workaround above can be used (i.e. manually specifying the TLS version).

### 'System.MethodAccessException' when calling Helpers.GetMachineCode
In some Windows environments (e.g. when developing Excel addins), it might not be feasible to call Helpers.GetMachineCode on .NET Framework 4.6. The reason for this is the call we make to `System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform`. To fix this, we have added a boolean flag in `Helpers` class. Before calling `Helpers.GetMachineCode` or `Helpers.IsOnRightMachine`, please set `Helpers.WindowsOnly=True`.

```cs
Helpers.WindowsOnly = true;
var machineCode = Helpers.GetMachineCode();
```

If the approach above does not work, please try the following call instead:

```cs
var machineCode = SKGL.SKM.getMachineCode(SKGL.SKM.getSHA1);
```

### Turn off KeepAlive
In order to perform API calls with KeepAlive disabled, please set `HelperMethods.KeepAlive=False`. If you want to remove all references to code that uses KeepAlive that is true, you can compile the library with the `KeepAliveDisabled` flag, which is added the same way as `SYSTEM_MANAGEMENT` mentioned earlier. If you have multiple flags, they can be separated with a semicolon.

### Proxy settings
To change proxy settings, you can use the variable `HelperMethods.proxy`.

## Old examples

### Check Against Time Rollback
In order to make sure that the local time (date and time) wasn't changed by the user, the following code can be used.
```
public void HasLocalTimeChanged()
{
    bool hasChanged = SKGL.SKM.TimeCheck();

    if(hasChanged)
    {
        Debug.WriteLine("The local time was changed by the user. Validation fails.");
    }
    else
    {
        Debug.WriteLine("The local time hasn't been changed. Continue validation.");
    }
}
```

### Calculating Machine code
Machine code can be calculated with the function below. Any other hash algorithm will do, as long as it only contains letters and digits only.
```
public void TestingHashes()
{
    //eg. "61843235" (getEightDigitsLongHash)
    //eg. "D38F13CAB8938AC3C393BC111E1A85BB4BA2CCC9" (getSHA1)
    string machineID1 = SKGL.SKM.getMachineCode(SKGL.SKM.getEightDigitsLongHash);
    string machineID2 = SKGL.SKM.getMachineCode(SKGL.SKM.getSHA1);
}
```

## Devolens License Server ML-DSA pilot

With .NET 10 and a supported OS crypto provider, use `SKM.V3.Methods.LicenseServerMlDsa.Activate` or `GetKey` to obtain the response. Save it for offline use and call `LicenseServerMlDsa.Verify` with the pinned server public key, expected product ID and license key.

Request the pilot format from the on-premises License Server with `LicenseFormat=MLDsaV1` on the form POST to `Activate` or `GetKey`. Apply the application's machine, lease and expiry rules to the authenticated claims. Existing RSA requests use the established SDK methods.

## Verify licenses with Key.Activate and Key.GetKey

On .NET 10, pass the trusted public key to the model-based overloads to select the signature algorithm. Use RSA XML for RSA. For ML-DSA-44, use a supported OS crypto provider and pass either PEM or a one-line Base64 SubjectPublicKeyInfo public key.

The SDK validates the public key before sending the request and verifies the signed license before returning a successful `KeyInfoResult`. Continue to check the result, then apply your application's machine, expiry, and lease rules. For RSA, check `result.Metadata?.VerifySignature(publicKey) == true` before using the metadata. For ML-DSA, the SDK reads the metadata from the verified payload.

If your access token hides the machine limit, an ML-DSA license reports `MaxNoOfMachines` as `-1`. This means the limit is unknown. A value of `0` means unlimited. Only call `Helpers.GetFloatingLicenseInformation` when both the limit and the number of used machines are available.

```csharp
using SKM.V3;
using SKM.V3.Methods;
using SKM.V3.Models;

var publicKey = "YOUR_ONE_LINE_ML_DSA_44_PUBLIC_KEY";
var token = "YOUR_ACTIVATE_AND_GET_KEY_ACCESS_TOKEN";
var key = "YOUR_LICENSE_KEY";
const int productId = 1234;
var machineCode = Helpers.GetMachineCodePI(v: 2);
var serverUrl = "http://licenses.internal:8080"; // Use null for the hosted API.

var activated = Key.Activate(token, new ActivateModel
{
    ProductId = productId,
    Key = key,
    MachineCode = machineCode,
    LicenseServerUrl = serverUrl
}, publicKey);

var current = Key.GetKey(token, new KeyInfoModel
{
    ProductId = productId,
    Key = key,
    LicenseServerUrl = serverUrl
}, publicKey);

if (activated.Result == ResultType.Success)
    activated.LicenseKey.SaveToFile("license.skm");

var loaded = new LicenseKey().LoadFromFile("license.skm", publicKey);
```

Use the publisher key for hosted or relayed signatures and the License Server response key for locally signed licenses. The same offline loader accepts RSA or ML-DSA-44 keys and returns `null` when verification fails. Check the loaded license's product ID and license key against the expected values, then apply your offline license rules.

Existing RSA applications can continue using their current overloads. If your application uses `ConfiguredKey`, it remains available with the same configuration and return types.

### Verifying ML-DSA activation files

Call `LicenseServerMlDsa.VerifyActivationFile` with the downloaded `.skm` path, the trusted publisher public key in SubjectPublicKeyInfo PEM, the expected product ID, and the expected license key. The file loader accepts files up to 8 MiB and returns the verified license claims.

For a response signed by a local License Server, use `LicenseServerMlDsa.Verify` with the trusted License Server response public key. If the server forwards a hosted response, verify it with the trusted publisher public key. Apply the application's expiry, machine, and lease rules to the authenticated claims.
