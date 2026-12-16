# Cryptolens Licensing for .NET

This API serves as a layer that simplifies communication with Cryptolens Web API 2 and 3 (https://app.cryptolens.io/docs/api).

> You can access the documentation of the library at https://help.cryptolens.io/api/dotnet/.

Please check out our guide on common errors during integration: https://help.cryptolens.io/faq/index#troubleshooting-api-errors

## Getting started

Install [Cryptolens.Licensing](https://www.nuget.org/packages/Cryptolens.Licensing/) for Windows or [Cryptolens.Licensing.CrossPlatform](https://www.nuget.org/packages/Cryptolens.Licensing.CrossPlatform/) for Linux, macOS, Unity or Mono. In Visual Studio, install the package in NuGet Package Manager. From the command line, choose the matching command below.

```shell
dotnet add package Cryptolens.Licensing --version 4.0.55
```

```shell
dotnet add package Cryptolens.Licensing.CrossPlatform --version 4.0.55
```

### Verify a license with Key.Activate

On .NET 10 or later, pass your public key as the third argument to `Key.Activate`. The SDK selects the signature format and verifies the response. Existing applications can keep using the earlier RSA overloads or `ConfiguredKey`.

For hosted licensing, copy the RSA public key as XML from QuickStart or the one-line **ML-DSA Publisher Public Key** from **Account Security**. The SDK also accepts the ML-DSA public key in PEM format. Use an access token with **Activate** permission and replace the sample product ID and license key with your own.

For both `Key.Activate` and `Key.GetKey`, the verified overloads need the license key in the response. If you restrict the fields returned by the access token or set `FieldsToReturn`, keep the **Key** field visible.

```csharp
using SKM.V3;
using SKM.V3.Methods;
using SKM.V3.Models;

var publicKey = "YOUR_PUBLIC_KEY";
var token = "YOUR_ACCESS_TOKEN";
var request = new ActivateModel
{
    ProductId = 1234,
    Key = "YOUR_LICENSE_KEY",
    MachineCode = Helpers.GetMachineCodePI(v: 2)
};

var result = Key.Activate(token, request, publicKey);
if (result.Result == ResultType.Error || result.LicenseKey == null)
{
    System.Console.WriteLine(result.Message);
    return;
}

var license = result.LicenseKey;
// Check the license conditions your application relies on before enabling features.
```

The SDK checks that the signed product ID and license key match the request. License keys are compared case-insensitively. Your application still needs to enforce its [license conditions](https://help.cryptolens.io/examples/key-verification), including expiry, machine locking, features and floating leases where applicable.

To check a license without activating a device, use an access token with **GetKey** permission.

```csharp
var current = Key.GetKey(token, new KeyInfoModel
{
    ProductId = request.ProductId,
    Key = request.Key
}, publicKey);
```

### Refresh a verified license

Call `license.Refresh(token)` with a token that has **GetKey** permission. The SDK verifies the update with the same public key before replacing the license. If the call returns `false`, the previous license is unchanged. Check the updated license conditions before enabling features or saving the license again.

The SDK keeps a custom `LicenseServerUrl` only in memory. After loading a saved license, `Refresh` uses the hosted API. To refresh through a local License Server after restarting your application, call the verified `Key.GetKey` overload with your configured `LicenseServerUrl` and public key.

### Metadata and floating licenses

Set `Metadata = true` on the request if you need metadata. The overloads that take a public key verify the separate RSA metadata signature when metadata is present. If that signature is missing or invalid, the call returns `ResultType.Error`. For ML-DSA, the SDK reads metadata from the signed payload. Access token permissions can still make `result.Metadata` null.

To check floating license usage without activating a machine, set `Metadata = true` and `FloatingTimeInterval = 120` on the `KeyInfoModel` passed to `Key.GetKey`. Replace `120` with the interval in seconds you use for activation. After a successful call, read `current.Metadata?.UsedFloatingMachines`. A missing value or `-1` means the count is unavailable.

For a floating activation, use the same request and result to check availability.

```csharp
if (Helpers.TryGetFloatingLicenseInformation(request, result, out var seats))
    System.Console.WriteLine(seats.AvailableDevices);
else
    System.Console.WriteLine("Seat counts are unavailable.");
```

If `result.LicenseKey.Refresh(token)` succeeds, `result.Metadata` still holds the old usage count. To check availability again, call `Key.GetKey` as described above and pass the new result to `TryGetFloatingLicenseInformation` with the original activation request.

Seat availability requires a positive machine limit and a known usage count. A limit of `0` can mean unlimited devices or a limit hidden in an RSA response. The SDK reports an omitted ML-DSA limit as `-1`. If availability cannot be calculated, `TryGetFloatingLicenseInformation` returns `false` and sets the output to `null`. The existing `GetFloatingLicenseInformation` methods now throw `ArgumentException` in this case. See the [release notes](https://github.com/Cryptolens/cryptolens-dotnet/blob/master/Cryptolens.Licensing/articles/v4055.md).

### Offline verification and License Server

After the license passes your checks, save the signed response. Load it with the same trusted public key on the next launch.

```csharp
license.SaveToFile("license.skm");

// On the next launch
var saved = new LicenseKey().LoadFromFile("license.skm", publicKey);
```

The loader returns `null` if verification fails. Check the expected product ID, license key, age and other [offline license conditions](https://help.cryptolens.io/examples/offline-verification) before using a saved license.

For a local License Server, set `LicenseServerUrl` on the request. Use the License Server response public key for locally signed responses and the publisher public key for relayed Devolens responses.

For a downloaded ML-DSA activation file, `LicenseServerMlDsa.VerifyActivationFile(path, publicKey, productId, licenseKey)` verifies the file against the publisher key and expected license. It accepts files up to 8 MiB.

### Example code
* [Key verification](https://help.cryptolens.io/examples/key-verification)
* [Offline verification](https://help.cryptolens.io/examples/offline-verification)

### Recommended articles

* [Unity 3D / Mono](https://help.cryptolens.io/getting-started/unity)
* [AutoCAD](https://cryptolens.io/2019/01/autocad-plugin-software-licensing/)
* [Rhinoceros / Grasshoper](https://cryptolens.io/2019/01/protecting-rhinoceros-plugins-with-software-licensing/)
* [Excel / Office Addins](https://help.cryptolens.io/getting-started/excel)

## Compatibility

- **.NET 10 and later** support the public key overloads in both packages. Check `LicenseServerMlDsa.IsSupported` before choosing ML-DSA-44 on a device.
- **.NET Framework and .NET Standard 2.0** can use the existing RSA methods. When using the older overloads, verify the license and any separately signed metadata explicitly. RSA metadata verification is available on .NET Framework 4.6 and later and .NET Standard 2.0.
- **Unity and Mono** can use the [cross-platform package](https://help.cryptolens.io/getting-started/unity), which omits System.Management. To build it from source, use `Cryptolens.Licensing.CrossPlatform.csproj`.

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
