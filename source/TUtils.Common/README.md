# TUtils2.Common

`TUtils2.Common` provides the `TUtils.Common` library for .NET 10: state machines,
structured logging, async utilities, indexed collections, and cryptography.

## Installation

In a project targeting `net10.0`, run:

```sh
dotnet add package TUtils2.Common
```

Use the versioned install command on this package page to install the specific release
described here.

## Key classes and interfaces

| Class or interface | Description |
| --- | --- |
| `ILogWriter` | Interface for pluggable log writers |
| `Log4NetWriter` | log4net implementation of `ILogWriter` |
| `LogConsoleWriter` | Console log writer with optional debug output |
| `LoggerExtension` | `Log()` and logging initialization extensions |
| `TFilePath` | File path manipulation, parsing, and file operation helpers |
| `CommandLineArgs` | Typed command-line arguments and generated usage text |
| `TSemaphore` | Wrapper around `SemaphoreSlim` |
| `AsyncEvent`, `AsyncEvent<TResult>` | Awaitable events with optional result values |
| `AsyncThreadStarter` | Thread startup with async and cancellation support |
| `TThreadStorage<T>` | Thread-bound object storage |
| `IndexedTable<T1, T2>` and higher arities | Collections indexed by multiple keys |
| `ICertificateProvider`, `CertificateProvider` | RSA certificate loading from files, Base64, or the Windows certificate store |
| `ISymmetricCryptProvider`, `SymmetricCryptProvider` | AES encryption for text and binary data |
| `IUniqueTimeStampCreator`, `UniqueTimeStampCreator` | Thread-safe unique timestamp generation |
| `ISystemTimeProvider`, `SystemTimeProvider` | System time abstraction for testing |
| `IDebouncer`, `Debouncer` | Signal debouncing |
| `IDIContainer` | Dependency injection container abstraction |
| `ILazy<T>`, `Lazy<T>` | Lazy loading with DI container integration |
| `ITransactionService` | Transaction management abstraction |
| `AssemblyLib` | Assembly search and reflection utilities |

## State machine source generator

This example tracks a connector with two states: `Disconnected` and `Connected`. The
`Connect` and `Disconnect` signals switch between them; a signal that requests the current
state is explicitly ignored. Signals are dispatched directly, without a message bus or
any network I/O.

Visual Studio and `dotnet build` load the generator from the package; no separate analyzer
reference is needed.

### 1. Declare the states and signals

Add `ConnectorStateMachine.cs` to your project:

```csharp
using TUtils.Common.StateMachine;

[GenerateStateMachine(
    Signals = new[] { "Connect", "Disconnect" },
    States = new[] { "Disconnected", "Connected" },
    InitialState = "Disconnected")]
public sealed partial class ConnectorStateMachine { }
```

Use a top-level partial class named `XXXStateMachine`. Here `XXX` is `Connector`, so the
generator creates `IConnectorSignalExecuter`, `ConnectorSignalConnect`,
`ConnectorSignalDisconnect`, `ConnectorStateDisconnected`, `ConnectorStateConnected`,
`ConnectorSignalBase`, `ConnectorStateBase`, and `ConnectorContext`. `InitialState` must
name one of the listed states. Build errors about missing signal handlers are expected
until the next step.

### 2. Implement the behavior of each state

The generator declares the state classes without implementing the signal handlers. Add the
handwritten parts in `ConnectorStates.cs`, in the same namespace as the machine:

```csharp
using System.Threading.Tasks;

public sealed partial class ConnectorStateDisconnected
{
    public override Task OnSignalConnect(ConnectorSignalConnect signal) => Switch2State(Context.Connected);
    public override Task OnSignalDisconnect(ConnectorSignalDisconnect signal) => Task.CompletedTask;
}

public sealed partial class ConnectorStateConnected
{
    public override Task OnSignalConnect(ConnectorSignalConnect signal) => Task.CompletedTask;
    public override Task OnSignalDisconnect(ConnectorSignalDisconnect signal) => Switch2State(Context.Disconnected);
}
```

You do not write state constructors or repeat their base types. `Context.Connected` and
`Context.Disconnected` are the generated state instances. Each concrete state must override
**every** signal handler, including signals that it ignores. For example, remove
`ConnectorStateDisconnected.OnSignalDisconnect` and the compiler reports `CS0534`.
Returning `Task.CompletedTask` explicitly ignores the signal.

### 3. Create the machine and trigger signals

This example uses top-level statements to create the machine and send two signals:

```csharp
using System;

var connector = await ConnectorStateMachine.CreateAsync(new ConnectorContext());
Console.WriteLine(connector.CurrentState.StateName);

await connector.Trigger(new ConnectorSignalConnect());
Console.WriteLine(connector.CurrentState.StateName);

await connector.Trigger(new ConnectorSignalDisconnect());
Console.WriteLine(connector.CurrentState.StateName);
```

`CreateAsync` populates the context and enters the initial state. `Trigger` dispatches the
signal to the current state and awaits its handler, including the `Switch2State` call.
The example prints:

```text
Disconnected
Connected
Disconnected
```

Give each machine its own context instance. If states need services or configuration, add
those in a handwritten `partial class ConnectorContext`.

## Logging with extension methods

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

## Cryptographic utilities

### Symmetric encryption (AES)

`SymmetricCryptProvider` encrypts text or binary data with a shared key using AES-CBC with
PKCS#7 padding. The ciphertext is returned with its IV but no authentication tag. Prefer
authenticated encryption such as `AesGcm` for new applications.

```csharp
using System;
using TUtils.Common.Security.Symmetric;
using TUtils.Common.Security.Symmetric.AesCryptoServiceProvider;
using TUtils.Common.Security.Symmetric.Common;

ISymmetricCryptProvider provider = new SymmetricCryptProvider();
using var encryptor = provider.Create();
var encrypted = encryptor.Encrypt(new PlainText("My secret text"));

using var decryptor = provider.Create(encryptor.Secret);
Console.WriteLine(decryptor.Decrypt(encrypted).Text); // My secret text
```

For binary data, pass a `PlainData` to `Encrypt` and retain the returned `EncryptedData`
with its IV. Keep the shared key separate from the ciphertext.

### Asymmetric encryption (RSA) and certificates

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

| Extended type | Extension method | Description |
| --- | --- | --- |
| **String extensions** | | |
| `string` | `IsNullOrEmpty()`, `IsEmpty()` | Check if the string is null or empty |
| `string` | `EqualsIgnoreCase(string)` | Compare after lowercasing with the current culture; not null-safe |
| `string` | `ContainsIgnoreCase(string)` | Search after lowercasing with the current culture |
| `string` | `ToInt(int defaultValue)` | Convert to an integer with fallback |
| `string` | `Left(int count)`, `Right(int count)` | Extract a substring from the start or end |
| `string` | `RemoveLeft(int)`, `RemoveRight(int)` | Remove characters from the start or end |
| `string` | `RemoveWhitespaces()` | Remove spaces and tabs |
| `string` | `Combine(string path2)` | Combine file paths via `Path.Combine` |
| `string` | `FromHexStringToByteArray()` | Decode hexadecimal bytes |
| `string` | `FromAsciiStringToByteArray()` | Convert an ASCII string to bytes |
| `string` | `ToUTF8CodedByteArray()` | Encode a UTF-8 string |
| `string` | `ToByteArrayFromBase64String()` | Decode Base64 bytes |
| `string` | `DeserializeByTUtils<T>()` | Deserialize JSON to `T` |
| **Collection extensions** | | |
| `T[]` | `Append(params T[] items)` | Concatenate arrays |
| `IEnumerable<T>` | `IsNullOrEmpty()`, `IsNotNullOrEmpty()` | Check for null or empty collections |
| `IEnumerable<T>` | `ForEach(Action<T>)` | Invoke an action for each element |
| `IEnumerable<T>` | `AreEquals(IEnumerable<T>)` | Use element `Equals`, stopping at the first null in the source; prefer `SequenceEqual` for standard sequence equality |
| `IList<T>` | `RemoveWhere(Func<T, bool>)` | Remove matching items |
| `List<T>` | `SetRange(IEnumerable<T>)` | Replace the list contents |
| **Type and object extensions** | | |
| `object` | `TryConvertToType<T>(out T, T defaultValue)` | Attempt conversion; this overload can throw |
| `object` | `SerializeByTUtils()` | Serialize to JSON |
| `Type` | `HasInterface(Type interfaceType)` | Check if a type implements an interface |
| `byte`, `ushort`, `int`, `uint`, `long`, `ulong`, `string` | `AsEnum<TEnum>(TEnum unknownValue)` | Convert to an enum; conversion can throw |
| `short`, `ushort`, `int`, `uint`, `long`, `ulong`, `byte[]` | `ToHex()` | Format as hexadecimal |
| **Byte array extensions** | | |
| `byte[]` | `AreEqual(byte[] other)` | Compare byte arrays |
| `byte[]` | `ConcatBytes(byte[] other)` | Concatenate byte arrays |
| `byte[]` | `SubBytes(int startIdx, int count)` | Slice a byte array |
| `byte[]` | `ToBase64String()` | Encode Base64 |
| `byte[]` | `ToStringFromUTF8CodedByteArray()` | Decode a UTF-8 string |
| **Exception extensions** | | |
| `Exception` | `DumpException()` | Format exception details, including inner exceptions |
| `Exception` | `FindInnerException(Type)` | Find an exact type match in the exception or its inner exceptions |
| **Task extensions** | | |
| `Task`, `Task<T>` | `LogExceptions()` | Log task faults; cancels the returned task if the original succeeds |
| `Task<T>` | `WaitAndGetResult(CancellationToken)` | Wait synchronously; the token cancels the wait, not the task |
| **Reflection extensions** | | |
| `T` | `GetMemberName(x => x.Property)` | Extract a member name at runtime from a typed expression |
