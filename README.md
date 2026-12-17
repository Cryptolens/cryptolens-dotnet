# Cryptolens Licensing for .NET

Use the Cryptolens .NET SDK to activate and verify licenses in your application.

[API reference](https://help.cryptolens.io/api/dotnet/) | [Troubleshooting](https://help.cryptolens.io/faq/index#troubleshooting-api-errors) | [Release notes](https://github.com/Cryptolens/cryptolens-dotnet/blob/master/Cryptolens.Licensing/articles/v4055.md)

## Getting started

On Windows, install [Cryptolens.Licensing](https://www.nuget.org/packages/Cryptolens.Licensing/).

```shell
dotnet add package Cryptolens.Licensing --version 4.0.55
```

For Linux, macOS, Unity or Mono, use [Cryptolens.Licensing.CrossPlatform](https://www.nuget.org/packages/Cryptolens.Licensing.CrossPlatform/).

```shell
dotnet add package Cryptolens.Licensing.CrossPlatform --version 4.0.55
```

### Activate a license

Pass your public key as the third argument to `Key.Activate` or `Key.GetKey`. Both methods verify the signature and check that the product ID and license key match the request. For RSA, copy the XML public key from the [Quick Start guide](https://app.cryptolens.io/docs/api/v3/QuickStart). For ML-DSA-44 on .NET 10 or later, copy the one-line publisher public key from [Account Security](https://app.cryptolens.io/Security#license-signing-keys).

Use an access token with **Activate** permission. If you restrict the fields returned by the API, keep the **Key** field visible.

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

### Recommended articles

* [Key verification](https://help.cryptolens.io/examples/key-verification)
* [Offline verification](https://help.cryptolens.io/examples/offline-verification)
* [License Server](https://github.com/Cryptolens/license-server)
* [Unity 3D / Mono](https://help.cryptolens.io/getting-started/unity)
* [AutoCAD](https://cryptolens.io/2019/01/autocad-plugin-software-licensing/)
* [Rhinoceros / Grasshoper](https://cryptolens.io/2019/01/protecting-rhinoceros-plugins-with-software-licensing/)
* [Excel / Office Addins](https://help.cryptolens.io/getting-started/excel)

## Compatibility

- **RSA** works with the public key overloads on .NET 10 and later in both 4.0.55 packages. Building from this branch also enables these calls on .NET Framework 3.5, .NET Framework 4.6 and later, and .NET Standard 2.0, including apps targeting .NET 6 through 9.
- **ML-DSA-44** requires .NET 10 or later and operating system support. Check `LicenseServerMlDsa.IsSupported` before choosing ML-DSA-44 on a device.
- **Existing RSA integrations** can keep their current calls. If you use the two-argument overloads, request a signed response and verify the license and any separately signed metadata explicitly.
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
