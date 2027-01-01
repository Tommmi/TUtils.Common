# TUtils.Common
`TUtils2.Common` provides the core `TUtils.Common` library, including logging, asynchronous
utilities, and state machines. The repository also contains `TUtils.Common.EF` for Entity
Framework Core, `TUtils.Common.MVC` for ASP.NET Core MVC, and the independently packaged
[permutation optimizer](source/TUtils.Common.Optimizer/README.md) (`TUtils2.Common.Optimizer`).

The libraries target .NET 10. The state machine generator targets .NET Standard 2.0 so it can
run inside the compiler. Use the .NET 10 SDK selected by `global.json` to build from source.
From the repository root:

```powershell
dotnet test .\source\TUtils3.sln
```

`TUtils.Common.EF` is not part of `TUtils3.sln`; build its project directly if needed.

## History
See the [project history](documentation/history.md).

## Contents

### TUtils.Common.dll

#### Requirements
In a .NET 10 project, install the core library with `dotnet add package TUtils2.Common`.
NuGet restores its dependencies (`log4net` and `System.Data.SqlClient`) automatically.

#### Classes and Interfaces

| Class/Interface  | Description |
| ------ | ----------- |
| **Logging Framework** |  |
| ILogWriter     | System interface for pluggable log writers |
| Log4NetWriter       | Log4Net implementation of ILogWriter |
| LogConsoleWriter | Console implementation of ILogWriter, with optional debug output |
| LoggerExtension | `Log()` and logging initialization extensions |
| **File System & Path Utilities** |  |
| TFilePath     | File path manipulation with parsing into components and static helper methods for file operations |
| CommandLineArgs       | Command line argument parsing with type-safe definitions and automatic USAGE text generation |
| **Async & Threading** |  |
| TSemaphore | SemaphoreSlim Wrapper |
| AsyncEvent, AsyncEvent\<TResult\> | Events for asynchronous waiting with await keyword and optional result values |
| AsyncThreadStarter       | Creates threads with async/await support and cancellation token handling |
| TThreadStorage\<T\>       | Thread-bound object storage for thread-local data |
| **Data Structures** |  |
| IndexedTable\<T1,T2\>...       | Performance-optimized indexed collections with automatic dictionary creation for fast lookups by multiple keys |
| **Security & Cryptography** |  |
| ICertificateProvider, CertificateProvider | Asymmetric RSA certificate management - loading from files, Windows store, or Base64 strings [see here](#asymmetric-encryption-rsa-and-certificates) |
| ISymmetricCryptProvider, AesGcmCryptProvider | Authenticated AES-256-GCM encryption for text and binary data [see here](#symmetric-encryption-aes) |
| **Utilities** |  |
| IUniqueTimeStampCreator, UniqueTimeStampCreator | Thread-safe unique timestamp generation |
| ISystemTimeProvider, SystemTimeProvider | System time abstraction (useful for testing with mocks) |
| IDebouncer, Debouncer | Signal debouncing - prevents rapid repeated signal handling |
| IDIContainer | Technology-independent dependency injection container abstraction |
| `ILazy<T>`, `Lazy<T>` | Lazy loading abstraction with DI container integration |
| ITransactionService | Transaction management abstraction |
| AssemblyLib | Utility library for searching and manipulating assemblies |

## State machine source generator

This example tracks a connector through `Disconnected`, `Connecting`, and `Connected`.
`Connect` enters `Connecting`, where a lifecycle hook simulates asynchronous connection
setup. `Disconnect` returns the connector to `Disconnected`. The example uses only
`TUtils2.Common`, with no message bus or network I/O.

### 1. Declare the states and signals

Add `ConnectorStateMachine.cs` to your project:

```csharp
using TUtils.Common.StateMachine;

[GenerateStateMachine(
    Signals = new[] { "Connect", "Disconnect" },
    States = new[] { "Disconnected", "Connecting", "Connected" },
    InitialState = "Disconnected")]
public sealed partial class ConnectorStateMachine { }
```

Use a top-level partial class named `XXXStateMachine`. Here `XXX` is `Connector`, so the
generator creates `IConnectorSignalExecuter`, `ConnectorSignalConnect`,
`ConnectorSignalDisconnect`, `ConnectorStateDisconnected`, `ConnectorStateConnecting`,
`ConnectorStateConnected`, `ConnectorSignalBase`, `ConnectorStateBase`, and `ConnectorContext`.
`InitialState` must name one of the listed states. Build errors about missing signal handlers
are expected until the next step.

### 2. Implement the behavior of each state

The generator declares the state classes without implementing the signal handlers. Add the
handwritten states and context in `ConnectorStates.cs`, in the same namespace as the machine:

```csharp
using System;
using System.Threading.Tasks;

public sealed partial class ConnectorStateDisconnected
{
    public override Task OnSignalConnect(ConnectorSignalConnect signal) => Switch2State(Context.Connecting);
    public override Task OnSignalDisconnect(ConnectorSignalDisconnect signal) => Task.CompletedTask;
}

public sealed partial class ConnectorStateConnecting
{
    public override async Task OnEntered()
    {
        await Context.ConnectAsync();
        await Switch2State(Context.Connected);
    }

    public override Task OnSignalConnect(ConnectorSignalConnect signal) => Task.CompletedTask;
    public override Task OnSignalDisconnect(ConnectorSignalDisconnect signal) => Switch2State(Context.Disconnected);
}

public sealed partial class ConnectorStateConnected
{
    public override Task OnSignalConnect(ConnectorSignalConnect signal) => Task.CompletedTask;
    public override Task OnSignalDisconnect(ConnectorSignalDisconnect signal) => Switch2State(Context.Disconnected);
}

public partial class ConnectorContext(Func<Task> connect)
{
    public Task ConnectAsync() => connect();
}
```

You do not write state constructors or repeat their base types. The generated context
holds `Disconnected`, `Connecting`, and `Connected`. Each concrete state must override
**every** signal handler, including signals that it ignores. For example, remove
`ConnectorStateDisconnected.OnSignalDisconnect` and the compiler reports `CS0534`.
Returning `Task.CompletedTask` explicitly ignores the signal.

`OnEntered()` and `OnLeaving()` are optional lifecycle overrides inherited from the
framework, not signals to list in the attribute. The machine awaits `OnEntered()` after
a state becomes current, including at initialization, and `OnLeaving()` before switching
away from a state. Use them for setup and cleanup. Here `Connecting.OnEntered()` awaits
the setup provided by the context and transitions to `Connected` on success.

### 3. Create the machine and trigger signals

This example uses top-level statements to simulate a successful connection:

```csharp
using System;
using System.Threading.Tasks;

var context = new ConnectorContext(async () =>
{
    Console.WriteLine("Connecting");
    await Task.Delay(100);
});
var connector = await ConnectorStateMachine.CreateAsync(context);
Console.WriteLine(connector.CurrentState.StateName);

await connector.Trigger(new ConnectorSignalConnect());
Console.WriteLine(connector.CurrentState.StateName);

await connector.Trigger(new ConnectorSignalDisconnect());
Console.WriteLine(connector.CurrentState.StateName);
```

`CreateAsync` populates the context and enters `Disconnected`. The awaited `Connect` signal
does not complete until `Connecting.OnEntered()` has finished and entered `Connected`.
The example prints:

```text
Disconnected
Connecting
Connected
Disconnected
```

Give each machine its own context instance. The
[generated TestConnector example](source/TUtils.Common.Test/StateMachine/Generated/GeneratedTestConnector.cs)
uses the same lifecycle pattern in a larger state machine.

## Logging with Extension Methods

Initialize logging before calling `Log()`. The first initialization selects the backend.
Use `LogInfo`, `LogWarn`, and `LogError` for informational messages, warnings, and errors.
Set context values before starting child tasks to include the values in their log entries:

```csharp
using System.Threading.Tasks;
using TUtils.Common.Logging;
using TUtils.Common.Logging.Common;

var component = new object();
component.InitializeConsoleLogging(LogSeverityEnum.INFO);

var logger = component.Log();
logger.SetLoggingValue("sessionId", "abc123");
logger.LogInfo(map: () => new { message = "Started" });
logger.LogWarn(map: () => new { message = "Check the input" });

await Task.Run(() =>
{
    component.Log().LogInfo(map: () => new { message = "Background task executed" });
});
```

For log4net, configure it for the application and call `InitializeLog4NetLogging()` instead.
To log an exception, use `logger.LogError(e: exception)`.

`LogExceptions()` is not a transparent replacement for `await`: its fault-only continuation
is canceled when the original task succeeds, so the returned task is canceled rather than
returning the successful result. Use ordinary `await` (and log in a `catch` if needed)
when you need to preserve the task's result or status.

## Cryptographic Utilities

### Symmetric Encryption (AES)

Use `AesGcmCryptProvider` for new applications. It encrypts and authenticates data with a
shared 256-bit key. Decryption fails if the nonce, ciphertext, or authentication tag
was changed, or if the receiver uses a different key.

```csharp
using System;
using System.Text.Json;
using TUtils.Common.Security.Symmetric;
using TUtils.Common.Security.Symmetric.AesGcmCryptoServiceProvider;
using TUtils.Common.Security.Symmetric.Common;

ISymmetricCryptProvider provider = new AesGcmCryptProvider();
using var sender = provider.Create();
var sharedSecret = sender.Secret;
string transport = JsonSerializer.Serialize(sender.Encrypt(new PlainText("My secret text")));

using var receiver = provider.Create(sharedSecret);
var packet = JsonSerializer.Deserialize<EncryptedText>(transport)
    ?? throw new JsonException("Missing encrypted payload.");
Console.WriteLine(receiver.Decrypt(packet).Text); // My secret text
```

Distribute the shared key separately over a trusted channel; never include it in the
transport payload. `Create()` generates it securely. To import a key, pass a
`SymmetricSecret` containing 32 random bytes, not a password.

Send both payload fields: `IV` holds the 12-byte random nonce, and `Data` holds the
ciphertext followed by the 16-byte tag. `ToBase64String()` includes only `Data`, so it is
not a complete payload. For binary input, use `PlainData` and transport the resulting
`EncryptedData` the same way. With random nonces, rotate each key before it reaches
2^32 encryptions total across all senders. GCM authenticates the payload, but it does
not prevent replay or authenticate external metadata.

The existing `SymmetricCryptProvider` still uses unauthenticated AES-CBC for
compatibility. To migrate existing data, decrypt it separately with the legacy provider
and re-encrypt it with a new GCM key. The GCM provider never falls back to CBC.

### Asymmetric Encryption (RSA) and Certificates

Use an RSA public key to encrypt and verify signatures, and the matching private key to
decrypt and sign. Encryption uses OAEP with SHA-256; signatures use SHA-256 with PSS.
RSA can encrypt only short payloads; use authenticated symmetric encryption for bulk data.

This example creates a temporary self-signed certificate so no files or certificate store
are needed:

```csharp
using System;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using TUtils.Common.Security.Asymmetric.Common;
using TUtils.Common.Security.Asymmetric.RSACryptoServiceProvider;

using var rsa = RSA.Create(2048);
var request = new CertificateRequest("CN=TUtils Example", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
var now = DateTimeOffset.UtcNow;
using IPrivateCertificate privateCert = new PrivateCertificate(request.CreateSelfSigned(now.AddMinutes(-5), now.AddDays(1)));
using var publicCert = privateCert.ToPublicCertificate();

const string message = "Secret text";
var ciphertext = publicCert.Encrypt(message);
Console.WriteLine(privateCert.Decrypt(ciphertext)); // Secret text
var signature = privateCert.SignBase64(message);
Console.WriteLine(publicCert.Verify(message, signature)); // True
```

`Verify` checks the signature, not whether the certificate is trusted. For an existing PFX
file, use `X509CertificateLoader.LoadPkcs12FromFile` and wrap the result in
`PrivateCertificate`. `CertificateProvider.GetPrivateCertificateByFilePath` instead looks
for the matching private key in the local-machine Windows certificate store.

## Extensions

Most extensions are in `TUtils.Common.Extensions`. Task extensions are in
`System.Threading.Tasks`.

| Extended Type | Extension Method | Description |
| ------------- | ---------------- | ----------- |
| **String Extensions** | | |
| string | IsNullOrEmpty(), IsEmpty() | Checks if the string is null or empty |
| string | EqualsIgnoreCase(string) | Compares strings after lowercasing with the current culture; not null-safe |
| string | ContainsIgnoreCase(string) | Searches after lowercasing with the current culture |
| string | ToInt(int defaultValue) | Safe string to integer conversion with fallback |
| string | Left(int count), Right(int count) | Extract substring from start/end |
| string | RemoveLeft(int), RemoveRight(int) | Remove characters from start/end |
| string | RemoveWhitespaces() | Remove all spaces and tabs |
| string | Combine(string path2) | Path.Combine wrapper for file paths |
| string | FromHexStringToByteArray() | Convert hex string to byte array |
| string | FromAsciiStringToByteArray() | Convert ASCII string to byte array |
| string | ToUTF8CodedByteArray() | Convert string to UTF8 byte array |
| string | ToByteArrayFromBase64String() | Convert Base64 string to byte array |
| string | DeserializeByTUtils\<T\>() | Deserialize JSON to `T` |
| **Collection Extensions** | | **Array and collection utilities** |
| T[] | Append(params T[] items) | Concatenate arrays |
| IEnumerable\<T\> | IsNullOrEmpty(), IsNotNullOrEmpty() | Collection null/empty validation |
| IEnumerable\<T\> | ForEach(Action\<T\>) | Functional iteration over collections |
| IEnumerable\<T\> | AreEquals(IEnumerable\<T\>) | Uses element `Equals` and stops at the first null element in the source; prefer `SequenceEqual` for standard sequence equality |
| IList\<T\> | RemoveWhere(Func\<T, bool\>) | Conditional item removal |
| List\<T\> | SetRange(IEnumerable\<T\>) | Clear and replace list contents |
| **Type & Object Extensions** | | **Type conversion and reflection** |
| object | TryConvertToType\<T\>(out T, T defaultValue) | Attempt conversion; this overload can throw |
| object | SerializeByTUtils() | Object serialization to JSON |
| Type | HasInterface(Type interfaceType) | Check if type implements interface |
| byte, ushort, int, uint, long, ulong, string | AsEnum\<TEnum\>(TEnum unknownValue) | Convert a number or string to an enum; conversion can throw |
| short, ushort, int, uint, long, ulong, byte[] | ToHex() | Format as hexadecimal |
| **Byte Array Extensions** | | **Binary data manipulation** |
| byte[] | AreEqual(byte[] other) | Byte array comparison |
| byte[] | ConcatBytes(byte[] other) | Byte array concatenation |
| byte[] | SubBytes(int startIdx, int count) | Byte array slicing |
| byte[] | ToBase64String() | Convert byte array to Base64 string |
| byte[] | ToStringFromUTF8CodedByteArray() | Convert UTF8 byte array to string |
| **Exception Extensions** | | **Error handling utilities** |
| Exception | DumpException() | Format exception details, including inner exceptions |
| Exception | FindInnerException(Type) | Find an exact type match in the exception or its inner exceptions |
| **Task Extensions** | | **Async/await utilities** |
| Task, Task\<T\> | LogExceptions() | Log task faults; cancels the returned task if the original succeeds |
| Task\<T\> | WaitAndGetResult(CancellationToken) | Wait synchronously; the token cancels the wait, not the task |
| **Reflection Extensions** | | |
| T | `GetMemberName(x => x.Property)` | Extract a member name at runtime from a typed expression |











