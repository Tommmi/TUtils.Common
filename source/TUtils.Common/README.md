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
| [`AsyncEvent`, `AsyncEvent<TResult>`](#asyncevent) | Awaitable broadcast signals, with or without a result |
| `AsyncThreadStarter` | Thread startup with async and cancellation support |
| `TThreadStorage<T>` | Thread-bound object storage |
| [`[IndexedTable<TRow>]`](#typed-indexed-table-generator) | Generates typed tables, lookups, and reusable filters from a row type |
| `IndexedTable<T1, T2>` and higher arities | Collections indexed by multiple keys |
| `ICertificateProvider`, `CertificateProvider` | RSA certificate loading from files, Base64, or the Windows certificate store |
| `ISymmetricCryptProvider`, `AesGcmCryptProvider` | Authenticated AES-256-GCM encryption for text and binary data |
| `IUniqueTimeStampCreator`, `UniqueTimeStampCreator` | Thread-safe unique timestamp generation |
| `ISystemTimeProvider`, `SystemTimeProvider` | System time abstraction for testing |
| `IDebouncer`, `Debouncer` | Signal debouncing |
| `AssemblyLib` | Assembly search and reflection utilities |

## Typed indexed table generator

Indexed tables use dictionary lookups to find rows in memory. They build
single-column and multi-column indexes on demand.

### Set up a generated table

1. [Install `TUtils2.Common`](#installation) in your .NET 10 project and import
   `TUtils.Common`. The package includes the source generator; no separate
   analyzer reference is needed.
2. Define a row type with at least one public, readable instance property. These
   properties become the columns. An immutable record is a good fit.
3. Add `[IndexedTable<TRow>]` to a top-level, non-generic, non-static `partial`
   class. The class can be empty. At build time, the generator adds the table
   methods and a filter in the same namespace: `ClientAdressTable` gets
   `ClientAdressFilter`.

To try the generated API, paste this example into `Program.cs` of a .NET 10
console project with the package installed and run `dotnet run`.

```csharp
#nullable enable
using System;
using TUtils.Common;

var table = new ClientAdressTable();
var address = new Town("Berlin", "Main Street", "5", "10115");
table.Insert(new ClientAdressLine("Anna", "Meyer", address));
table.Insert(new ClientAdressLine("Ben", "Meyer", null));

var filter = ClientAdressFilter.ByVorname("Anna").AndNachname("Meyer");
foreach (ClientAdressLine line in table.Find(filter))
{
    Console.WriteLine($"{line.Vorname} {line.Nachname}"); // Anna Meyer
}

int removedCount = table.RemoveWhere(filter);
Console.WriteLine(removedCount); // 1

public sealed record Town(string City, string Street, string HouseNumber, string PostalCode);
public sealed record ClientAdressLine(string Vorname, string Nachname, Town? City);

[IndexedTable<ClientAdressLine>]
public sealed partial class ClientAdressTable { }
```

### Look up and update rows

`FindByVorname("Anna")` is the shortcut for a single column. `By...` starts an
immutable filter and `And...` returns a new filter with another equality condition.
Each column can appear once. An omitted column is ignored; `ByCity(null)` matches
only rows whose `City` is null. A non-null `Town` is compared as a whole record.

The values of all columns form the row key. Each column uses its own default
equality comparer; the equality or reference identity of `TRow` does not matter.
`Insert` throws `InvalidOperationException` if that key already exists. `Upsert`
inserts a missing key or replaces the row stored under the same key. Different
column values form a different key; to change an existing key, remove the old row
first. `Remove` matches the full key, even when passed a different row instance.

`RemoveWhere` returns the number of removed rows. `GetAllRows` and the lookups
return snapshots. Do not change the columns of a stored row; use immutable
column values so that keys keep their equality and hash codes while indexed.

A combined lookup covering all columns uses the row key directly. Other lookups
build an index on first use and reuse it regardless of the order or values of
their conditions. Inserting or removing rows maintains all built indexes, and
empty key buckets are removed. Different column combinations use separate
indexes. `Clear` drops both the rows and their indexes.

### Thread safety

A generated table instance is **not thread-safe**. If multiple threads share an
instance, use the same external lock for every access, including `Find` and
`FindBy...`: the first lookup can build an index. You can enumerate a returned
snapshot after releasing the lock, but the row objects themselves are not copied.

## State machine source generator

This example tracks a connector through `Disconnected`, `Connecting`, and `Connected`.
`Connect` enters `Connecting`, where a lifecycle hook simulates asynchronous connection
setup. `Disconnect` returns the connector to `Disconnected`. The example uses only
`TUtils2.Common`, with no message bus or network I/O.

Visual Studio and `dotnet build` load the generator from the package; no separate analyzer
reference is needed.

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

Give each machine its own context instance.

## Logging with extension methods

Initialize a logging backend once at application startup, before the first call to `Log()`.
The first initialization wins; the object used for initialization does not restrict which
objects can log. The following examples use separate programs so each can select its own
backend.

### Write console logs with named fields

Use `this.Log()` in an instance method or `component.Log()` from outside it. With
`LogSeverityEnum.INFO`, the console backend writes all three levels. `WARNING` omits
information entries, and `ERROR` writes only errors.

```csharp
using TUtils.Common.Logging;
using TUtils.Common.Logging.Common;

var importer = new Importer();
importer.InitializeConsoleLogging(LogSeverityEnum.INFO);
importer.Run(batchId: "batch-42", itemCount: 0);

sealed class Importer
{
    public void Run(string batchId, int itemCount)
    {
        this.Log().LogInfo(map: () => new { message = "Import started", batchId, itemCount });

        if (itemCount == 0)
            this.Log().LogWarn(map: () => new { message = "Batch contains no items", batchId });
    }
}
```

Each property from `map` becomes a named field for that entry. Values are rendered as text;
the built-in console backend prints semicolon-separated columns, not JSON. Pass
`writeToDebug: true` to `InitializeConsoleLogging` to use Debug output instead in a Debug
build. Keep the mapping expression inexpensive and do not include passwords, tokens, or keys.

### Carry request context into child tasks

Use `SetLoggingValue` for fields that belong on multiple entries, such as a request ID.
Set them before starting child work. `Log()` in the child task picks up the same caller
context, including the generated `CorrelationId`.

```csharp
using System.Threading.Tasks;
using TUtils.Common.Logging;
using TUtils.Common.Logging.Common;

var app = new object();
app.InitializeConsoleLogging(LogSeverityEnum.INFO);

this.Log().SetLoggingValue("requestId", "req-42");
this.Log().LogInfo(map: () => new { message = "Request received" });

await Task.Run(() =>
{
    this.Log().LogInfo(map: () => new { message = "Request processed", records = 3 });
});
```

Both entries include `requestId=req-42`; only the second includes `records=3`. Child
tasks that inherit an initialized context share its values, not a private copy. Use
per-entry `map` fields for values that differ between concurrent operations. If you need
isolated contexts, pass a separate `ICallerContext` to `component.Log(context)` for each
operation.

### Log async failures without changing the outcome

Pass the exception as `e:` to `LogError` to include its details. Log where you can add
diagnostic context, then use `throw;` if the caller still needs to handle the failure.

```csharp
using System;
using System.Threading.Tasks;
using TUtils.Common.Logging;
using TUtils.Common.Logging.Common;

var app = new object();
app.InitializeConsoleLogging(LogSeverityEnum.INFO);

Console.WriteLine(await LoadAsync(() => Task.FromResult(12)));
try
{
    await LoadAsync(() => Task.FromException<int>(new InvalidOperationException("Source unavailable")));
}
catch (InvalidOperationException)
{
    Console.WriteLine("The caller can still handle the failure.");
}

async Task<int> LoadAsync(Func<Task<int>> load)
{
    try
    {
        return await load();
    }
    catch (Exception e) when (e is not OperationCanceledException)
    {
        this.Log().LogError(map: () => new { operation = "Load records" }, e: e);
        throw;
    }
}
```

`LogExceptions()` is not a transparent replacement for `await`: its fault-only continuation
is canceled even when the original task succeeds. Use ordinary `await` with `catch` as above
to preserve successful results, cancellation, and exceptions.

### Route entries through log4net

To use log4net appenders and levels, select that backend instead of the built-in console
backend. For example, put this in `App.config` for a console application:

```xml
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <configSections>
    <section name="log4net" type="log4net.Config.Log4NetConfigurationSectionHandler, log4net" />
  </configSections>
  <log4net>
    <appender name="Console" type="log4net.Appender.ConsoleAppender">
      <layout type="log4net.Layout.PatternLayout">
        <conversionPattern value="%level %message%newline" />
      </layout>
    </appender>
    <root>
      <level value="INFO" />
      <appender-ref ref="Console" />
    </root>
  </log4net>
</configuration>
```

```csharp
using TUtils.Common.Logging;

var app = new object();
app.InitializeLog4NetLogging();
app.Log().LogInfo(map: () => new { message = "Sent through log4net" });
```

Change the appender or level in the log4net configuration without changing calls to `Log()`.

### Supply your own log writer

`InitializeLog4IndividualLogging` accepts an `ILogWriter`. Its `IsActive` method receives
filterable fields such as severity and namespace; `Write2LogFile` receives the full entry.
For example, this writer outputs one JSON object per entry:

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using TUtils.Common.Logging;
using TUtils.Common.Logging.Common;

var app = new object();
app.InitializeLog4IndividualLogging(new JsonConsoleWriter());
app.Log().LogInfo(map: () => new { message = "Import finished", records = 12 });

sealed class JsonConsoleWriter : ILogWriter
{
    public bool IsActive(Dictionary<Guid, ILogValue> logValues) => true;

    public void Write2LogFile(Dictionary<Guid, ILogValue> logValues)
    {
        var fields = logValues.Values.ToDictionary(value => value.Key.ElementName, value => value.Value);
        Console.WriteLine(JsonSerializer.Serialize(fields));
    }
}
```

## AsyncEvent

Use `AsyncEvent` to wake multiple asynchronous waiters, or `AsyncEvent<TResult>` to
deliver the same result to all of them. `WaitAsync()` registers a wait immediately,
even if you await the task later. `Rise()` or `Rise(value)` completes the waits that
are registered at that point. **Signals are not buffered:** if nobody is waiting
when you call `Rise()`, the next `WaitAsync()` still needs a new signal.

```csharp
using System.Threading;
using System.Threading.Tasks;
using TUtils.Common.Async;

using var ready = new AsyncEvent(cancellationToken: null);
Task firstWait = ready.WaitAsync();
Task secondWait = ready.WaitAsync();
ready.Rise();
await Task.WhenAll(firstWait, secondWait);

using var published = new AsyncEvent<int>(CancellationToken.None);
Task<int> firstResult = published.WaitAsync();
Task<int> secondResult = published.WaitAsync();
published.Rise(42);
int[] results = await Task.WhenAll(firstResult, secondResult); // Both values are 42.
```

In both variants, canceling the constructor token cancels the waits still
registered on the event. If the token is already canceled when you call
`WaitAsync()`, the call throws `OperationCanceledException` before returning a
task. `Dispose()` cancels the remaining registered waits, even without a token;
subsequent calls to `WaitAsync()` throw `ObjectDisposedException`.

## Cryptographic utilities

### Symmetric encryption (AES)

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
