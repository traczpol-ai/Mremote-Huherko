using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using HuherkoRemote.Security.MasterPassword.WindowsRuntime;
using NUnit.Framework;
using WinRT;
using Projected = Windows.Security.Credentials;
using ProjectedBuffer = Windows.Security.Cryptography.CryptographicBuffer;
using Foundation = Windows.Foundation;

namespace HuherkoRemote.Tests.Security.MasterPassword;

/// <summary>
/// Compares the own calls of the Windows Runtime with the metadata of Windows and with the Windows SDK projection, which the program used
/// before. A build machine has no Windows Hello, so signing with a real key is not tested here.
/// </summary>
public class WindowsRuntimeTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);

    [TestCase(typeof(IKeyCredentialManagerStatics), "Windows.Security.Credentials.IKeyCredentialManagerStatics")]
    [TestCase(typeof(IKeyCredential), "Windows.Security.Credentials.IKeyCredential")]
    [TestCase(typeof(IKeyCredentialRetrievalResult), "Windows.Security.Credentials.IKeyCredentialRetrievalResult")]
    [TestCase(typeof(IKeyCredentialOperationResult), "Windows.Security.Credentials.IKeyCredentialOperationResult")]
    [TestCase(typeof(ICryptographicBufferStatics), "Windows.Security.Cryptography.ICryptographicBufferStatics")]
    [TestCase(typeof(IBuffer), "Windows.Storage.Streams.IBuffer")]
    [TestCase(typeof(IAsyncInfo), "Windows.Foundation.IAsyncInfo")]
    [TestCase(typeof(IAsyncOperationOfBoolean), "Windows.Foundation.IAsyncOperation`1")]
    [TestCase(typeof(IAsyncOperationOfRetrievalResult), "Windows.Foundation.IAsyncOperation`1")]
    [TestCase(typeof(IAsyncOperationOfOperationResult), "Windows.Foundation.IAsyncOperation`1")]
    public void TheInterfacesAreThoseOfWindows(Type own, string name)
    {
        (Guid id, string[] methods, _) = ReadMetadata(name);
        string[] ownMethods = own.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly).OrderBy(method => method.MetadataToken).Select(method => method.Name).ToArray();

        // The identifiers of the generic ones are compared in TheIdentifiersOfGenericInterfacesAreThoseOfTheProjection.
        if (!name.EndsWith("`1")) Assert.That(own.GUID, Is.EqualTo(id));
        if (own == typeof(IBuffer)) return;
        Assert.That(ownMethods.Take(3), Is.EqualTo(new[] { "GetIids", "GetRuntimeClassName", "GetTrustLevel" }));
        Assert.That(ownMethods, Has.Length.GreaterThan(3));
        Assert.That(ownMethods.Skip(3), Is.EqualTo(methods.Take(ownMethods.Length - 3)));
    }

    [TestCase(typeof(KeyCredentialStatus), "Windows.Security.Credentials.KeyCredentialStatus")]
    [TestCase(typeof(KeyCredentialCreationOption), "Windows.Security.Credentials.KeyCredentialCreationOption")]
    [TestCase(typeof(AsyncStatus), "Windows.Foundation.AsyncStatus")]
    public void TheValuesAreThoseOfWindows(Type own, string name)
    {
        Dictionary<string, int> values = ReadMetadata(name).Values;

        Assert.That(values, Is.Not.Empty);
        foreach ((string value, int number) in values) Assert.That(Enum.GetName(own, number), Is.EqualTo(value));
    }

    [TestCase(typeof(IAsyncOperationOfBoolean), typeof(Foundation.IAsyncOperation<bool>))]
    [TestCase(typeof(IAsyncOperationOfRetrievalResult), typeof(Foundation.IAsyncOperation<Projected.KeyCredentialRetrievalResult>))]
    [TestCase(typeof(IAsyncOperationOfOperationResult), typeof(Foundation.IAsyncOperation<Projected.KeyCredentialOperationResult>))]
    [TestCase(typeof(ICompletedHandlerOfBoolean), typeof(Foundation.AsyncOperationCompletedHandler<bool>))]
    [TestCase(typeof(ICompletedHandlerOfRetrievalResult), typeof(Foundation.AsyncOperationCompletedHandler<Projected.KeyCredentialRetrievalResult>))]
    [TestCase(typeof(ICompletedHandlerOfOperationResult), typeof(Foundation.AsyncOperationCompletedHandler<Projected.KeyCredentialOperationResult>))]
    public void TheIdentifiersOfGenericInterfacesAreThoseOfTheProjection(Type own, Type projected) =>
        Assert.That(own.GUID, Is.EqualTo(GuidGenerator.CreateIID(projected)));

    // The program asks on a thread of the pool and signs on that of its windows.
    [Test]
    public void SupportIsReportedLikeBefore([Values(ApartmentState.MTA, ApartmentState.STA)] ApartmentState apartment)
    {
        string before = Outcome(async () => (await Projected.KeyCredentialManager.IsSupportedAsync()).ToString());

        string now = InApartment(apartment, () => Outcome(async () => (await KeyCredentials.IsSupportedAsync()).ToString()));

        Assert.That(now, Is.EqualTo(before));
        Assert.That(now, Is.EqualTo("True").Or.EqualTo("False"));
    }

    [Test]
    public void AMissingKeyIsReportedLikeBefore([Values(ApartmentState.MTA, ApartmentState.STA)] ApartmentState apartment)
    {
        string name = $"HuherkoRemote.Tests.{Guid.NewGuid():N}";
        string before = Outcome(async () => (await Projected.KeyCredentialManager.OpenAsync(name)).Status.ToString());

        string now = InApartment(apartment, () => Outcome(async () =>
        {
            (KeyCredentialStatus status, KeyCredential key) = await KeyCredentials.OpenAsync(name, CancellationToken.None);
            Assert.That(key, Is.Null);
            return status.ToString();
        }));

        TestContext.Out.WriteLine($"Opening a missing key: {now}");
        Assert.That(now, Is.EqualTo(before));
        Assert.That(Enum.GetNames<KeyCredentialStatus>(), Does.Contain(now));
    }

    // With Windows Hello, this would show its window.
    [Test]
    public void CreatingAKeyWithoutWindowsHelloFailsLikeBefore()
    {
        if (KeyCredentials.IsSupportedAsync().GetAwaiter().GetResult()) Assert.Ignore("This computer has Windows Hello");
        string name = $"HuherkoRemote.Tests.{Guid.NewGuid():N}";
        using CancellationTokenSource beforeLimit = new(TimeSpan.FromSeconds(15));
        string before = Outcome(async () => (await Projected.KeyCredentialManager.RequestCreateAsync(name, Projected.KeyCredentialCreationOption.FailIfExists).AsTask(beforeLimit.Token)).Status.ToString());

        using CancellationTokenSource nowLimit = new(TimeSpan.FromSeconds(15));
        string now = Outcome(async () => (await KeyCredentials.RequestCreateAsync(name, KeyCredentialCreationOption.FailIfExists, nowLimit.Token)).Status.ToString());

        TestContext.Out.WriteLine($"Creating a key: {now}");
        Assert.That(now, Is.EqualTo(before));
        Assert.That(now, Is.Not.EqualTo("Success"));
    }

    [Test]
    public void BuffersHoldTheSameBytes([Values(0, 1, 32, 256)] int length)
    {
        byte[] value = RandomNumberGenerator.GetBytes(length);

        IBuffer buffer = KeyCredentials.ToBuffer(value);
        IntPtr pointer = Marshal.GetIUnknownForObject(buffer);
        try
        {
            ProjectedBuffer.CopyToByteArray(MarshalInspectable<Windows.Storage.Streams.IBuffer>.FromAbi(pointer), out byte[] projected);
            Assert.That(projected ?? [], Is.EqualTo(value));
            Assert.That(KeyCredentials.ToArray(buffer), Is.EqualTo(value));
        }
        finally
        {
            Marshal.Release(pointer);
        }
    }

    [Test]
    public void NothingIsStartedAfterCancellation()
    {
        CancellationToken cancelled = new(true);
        FakeKey key = new(new FakeOperation());

        Assert.That(async () => await KeyCredentials.OpenAsync("HuherkoRemote.Tests", cancelled), Throws.InstanceOf<OperationCanceledException>());
        Assert.That(async () => await KeyCredentials.RequestCreateAsync("HuherkoRemote.Tests", KeyCredentialCreationOption.FailIfExists, cancelled), Throws.InstanceOf<OperationCanceledException>());
        Assert.That(async () => await new KeyCredential(key).RequestSignAsync([1], cancelled), Throws.InstanceOf<OperationCanceledException>());
        Assert.That(key.Data, Is.Null);
    }

    [Test]
    public void CancellingCancelsTheOperationAndWaitsForIt()
    {
        using CancellationTokenSource cancellation = new();
        FakeOperation operation = new();
        Task<bool> waiting = Wait(operation, cancellation.Token);
        Assert.That(waiting.IsCompleted, Is.False);

        cancellation.Cancel();

        Assert.That(async () => await waiting.WaitAsync(Limit), Throws.InstanceOf<OperationCanceledException>());
        Assert.That(operation.Cancellations, Is.EqualTo(1));
    }

    [Test]
    public void AFinishedOperationIsNotCancelled()
    {
        using CancellationTokenSource cancellation = new();
        FakeOperation operation = new() { Before = AsyncStatus.Completed };

        Assert.That(Wait(operation, cancellation.Token).WaitAsync(Limit).GetAwaiter().GetResult(), Is.True);

        cancellation.Cancel();
        Assert.That(operation.Cancellations, Is.Zero);
    }

    [TestCase(unchecked((int)0x80090016))]
    [TestCase(unchecked((int)0x80070005))]
    public async Task AnErrorKeepsItsNumber(int error)
    {
        FakeOperation operation = new() { Before = AsyncStatus.Error, Error = error };

        Exception thrown = await Assert.CatchAsync(async () => await Wait(operation, default).WaitAsync(Limit));

        Assert.That(thrown, Is.Not.InstanceOf<OperationCanceledException>());
        Assert.That(thrown.HResult, Is.EqualTo(error));
    }

    [Test]
    public void TheErrorForCancellingCountsAsCancelledLikeBefore()
    {
        FakeOperation operation = new() { Before = AsyncStatus.Error, Error = KeyCredentials.Cancelled };

        Assert.That(ExceptionHelpers.GetExceptionForHR(KeyCredentials.Cancelled), Is.InstanceOf<OperationCanceledException>());
        Assert.That(async () => await Wait(operation, default).WaitAsync(Limit), Throws.InstanceOf<OperationCanceledException>());
    }

    // The buffers are real ones, the key is not.
    [TestCase(nameof(KeyCredentialStatus.Success))]
    [TestCase(nameof(KeyCredentialStatus.UserCanceled))]
    [TestCase(nameof(KeyCredentialStatus.UserPrefersPassword))]
    public void TheSignatureOrTheReasonComesBack(string statusName)
    {
        KeyCredentialStatus status = Enum.Parse<KeyCredentialStatus>(statusName);
        byte[] challenge = RandomNumberGenerator.GetBytes(32), signature = RandomNumberGenerator.GetBytes(256);
        FakeKey key = new(new FakeOperation { Before = AsyncStatus.Completed, ResultStatus = status, Signature = signature });

        (KeyCredentialStatus Status, byte[] Signature) result = new KeyCredential(key).RequestSignAsync(challenge, default).WaitAsync(Limit).GetAwaiter().GetResult();

        Assert.That(key.Data, Is.EqualTo(challenge));
        Assert.That(result.Status, Is.EqualTo(status));
        Assert.That(result.Signature, Is.EqualTo(status == KeyCredentialStatus.Success ? signature : null));
    }

    [Test]
    public void OperationAndHandlerAreReleased()
    {
        (IntPtr pointer, IAsyncOperationOfBoolean operation, WeakReference handler) = RunRealOperation();
        try
        {
            Assert.That(() => operation.GetResults(), Throws.InstanceOf<InvalidComObjectException>());
            // Windows releases its own references to the operation and the handler a moment after it has called the handler.
            Assert.That(() =>
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                Marshal.AddRef(pointer);
                return (Marshal.Release(pointer), handler.IsAlive);
            }, Is.EqualTo((1, false)).After(10000, 50));
        }
        finally
        {
            Marshal.Release(pointer);
        }
    }

    // In a method of its own, so that no variable keeps the handler.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (IntPtr Pointer, IAsyncOperationOfBoolean Operation, WeakReference Handler) RunRealOperation()
    {
        IAsyncOperationOfBoolean operation = KeyCredentials.Manager.IsSupportedAsync();
        IntPtr pointer = Marshal.GetIUnknownForObject(operation);
        WeakReference reference = null;
        KeyCredentials.WaitAsync(operation, handler =>
        {
            reference = new WeakReference(handler);
            operation.put_Completed(handler);
        }, () => operation.GetResults(), default).WaitAsync(Limit).GetAwaiter().GetResult();
        return (pointer, operation, reference);
    }

    private static Task<bool> Wait(FakeOperation operation, CancellationToken cancellation)
    {
        IAsyncOperationOfBoolean typed = operation;
        return KeyCredentials.WaitAsync(operation, handler => typed.put_Completed(handler), () => typed.GetResults(), cancellation);
    }

    /// <returns>The result or what was thrown, to compare both ways.</returns>
    private static string Outcome(Func<Task<string>> call)
    {
        try
        {
            return Task.Run(call).WaitAsync(Limit).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException)
        {
            return "Cancelled";
        }
        catch (Exception ex) when (ex is not AssertionException)
        {
            return $"Error {ex.HResult:X8}";
        }
    }

    private static string InApartment(ApartmentState apartment, Func<string> call)
    {
        string result = null;
        Exception error = null;
        Thread thread = new(() =>
        {
            try
            {
                result = call();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(apartment);
        thread.Start();
        thread.Join();
        if (error != null) throw new InvalidOperationException("The call failed", error);
        return result;
    }

    private static (Guid Id, string[] Methods, Dictionary<string, int> Values) ReadMetadata(string name)
    {
        string space = name[..name.LastIndexOf('.')], type = name[(name.LastIndexOf('.') + 1)..];
        foreach (string file in Directory.GetFiles(Path.Combine(Environment.SystemDirectory, "WinMetadata"), "*.winmd"))
        {
            using PEReader image = new(File.OpenRead(file));
            MetadataReader reader = image.GetMetadataReader();
            foreach (TypeDefinition definition in reader.TypeDefinitions.Select(reader.GetTypeDefinition))
            {
                if (!reader.StringComparer.Equals(definition.Name, type) || !reader.StringComparer.Equals(definition.Namespace, space)) continue;
                // Two bytes, then the identifier in the same order as in Guid.
                Guid id = definition.GetCustomAttributes().Select(reader.GetCustomAttribute).Where(attribute => NameOf(reader, attribute) == "GuidAttribute")
                    .Select(attribute => new Guid(reader.GetBlobBytes(attribute.Value).AsSpan(2, 16))).SingleOrDefault();
                string[] methods = definition.GetMethods().Select(method => reader.GetString(reader.GetMethodDefinition(method).Name)).ToArray();
                Dictionary<string, int> values = definition.GetFields().Select(reader.GetFieldDefinition).Where(field => !field.GetDefaultValue().IsNil)
                    .ToDictionary(field => reader.GetString(field.Name), field => BitConverter.ToInt32(reader.GetBlobBytes(reader.GetConstant(field.GetDefaultValue()).Value)));
                return (id, methods, values);
            }
        }

        throw new AssertionException($"The metadata of Windows does not have {name}");
    }

    private static string NameOf(MetadataReader reader, CustomAttribute attribute)
    {
        if (attribute.Constructor.Kind != HandleKind.MemberReference) return null;
        EntityHandle parent = reader.GetMemberReference((MemberReferenceHandle)attribute.Constructor).Parent;
        return parent.Kind == HandleKind.TypeReference ? reader.GetString(reader.GetTypeReference((TypeReferenceHandle)parent).Name) : null;
    }

    private sealed class FakeKey(FakeOperation operation) : IKeyCredential
    {
        public byte[] Data { get; private set; }

        public IAsyncOperationOfOperationResult RequestSignAsync(IBuffer data)
        {
            Data = KeyCredentials.ToArray(data);
            return operation;
        }

        public void GetIids() => throw new NotSupportedException();
        public void GetRuntimeClassName() => throw new NotSupportedException();
        public void GetTrustLevel() => throw new NotSupportedException();
        public void get_Name() => throw new NotSupportedException();
        public void RetrievePublicKey() => throw new NotSupportedException();
        public void RetrievePublicKey(int blobType) => throw new NotSupportedException();
    }

    private sealed class FakeOperation : IAsyncInfo, IAsyncOperationOfBoolean, IAsyncOperationOfOperationResult, IKeyCredentialOperationResult
    {
        private Action<AsyncStatus> _completed;

        /// <summary>How it ended before the handler was set.</summary>
        public AsyncStatus Before { get; init; }

        public int Error { get; init; }
        public KeyCredentialStatus ResultStatus { get; init; }
        public byte[] Signature { get; init; }
        public int Cancellations { get; private set; }

        public void Cancel()
        {
            Cancellations++;
            _completed(AsyncStatus.Canceled);
        }

        public int get_ErrorCode() => Error;
        public void put_Completed(ICompletedHandlerOfBoolean value) => Set(status => value.Invoke(IntPtr.Zero, status));
        public void put_Completed(ICompletedHandlerOfOperationResult value) => Set(status => value.Invoke(IntPtr.Zero, status));
        bool IAsyncOperationOfBoolean.GetResults() => true;
        IKeyCredentialOperationResult IAsyncOperationOfOperationResult.GetResults() => this;
        public KeyCredentialStatus get_Status() => ResultStatus;
        void IAsyncInfo.get_Status() => throw new NotSupportedException();
        public IBuffer get_Result() => KeyCredentials.ToBuffer(Signature);

        public void GetIids() => throw new NotSupportedException();
        public void GetRuntimeClassName() => throw new NotSupportedException();
        public void GetTrustLevel() => throw new NotSupportedException();
        public void get_Id() => throw new NotSupportedException();
        public void get_Completed() => throw new NotSupportedException();

        private void Set(Action<AsyncStatus> completed)
        {
            _completed = completed;
            if (Before != AsyncStatus.Started) completed(Before);
        }
    }
}
