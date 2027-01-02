// Copyright (C) 2027 Huherko Remote contributors
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;

namespace HuherkoRemote.Security.MasterPassword.WindowsRuntime
{
    /// <summary>
    /// The keys of Windows Hello (Windows.Security.Credentials.KeyCredentialManager), called without the Windows SDK projection for
    /// .NET: its two libraries are under the Windows SDK License Terms, which do not fit the GPL.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal static class KeyCredentials
    {
        /// <summary>HRESULT_FROM_WIN32(ERROR_CANCELLED)</summary>
        internal const int Cancelled = unchecked((int)0x800704C7);

        internal static IKeyCredentialManagerStatics Manager => GetFactory<IKeyCredentialManagerStatics>("Windows.Security.Credentials.KeyCredentialManager");

        private static ICryptographicBufferStatics Buffers => GetFactory<ICryptographicBufferStatics>("Windows.Security.Cryptography.CryptographicBuffer");

        public static async Task<bool> IsSupportedAsync()
        {
            IAsyncOperationOfBoolean operation = Manager.IsSupportedAsync();
            return await WaitAsync(operation, handler => operation.put_Completed(handler), () => operation.GetResults(), CancellationToken.None);
        }

        /// <returns>The key, which the caller disposes of, or null and the reason.</returns>
        public static Task<(KeyCredentialStatus Status, KeyCredential Key)> OpenAsync(string name, CancellationToken cancellation) =>
            GetKeyAsync(name, text => Manager.OpenAsync(text), cancellation);

        /// <inheritdoc cref="OpenAsync"/>
        public static Task<(KeyCredentialStatus Status, KeyCredential Key)> RequestCreateAsync(string name, KeyCredentialCreationOption option, CancellationToken cancellation) =>
            GetKeyAsync(name, text => Manager.RequestCreateAsync(text, option), cancellation);

        private static async Task<(KeyCredentialStatus Status, KeyCredential Key)> GetKeyAsync(string name, Func<IntPtr, IAsyncOperationOfRetrievalResult> start, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            IAsyncOperationOfRetrievalResult operation = WithString(name, start);
            IKeyCredentialRetrievalResult result = await WaitAsync(operation, handler => operation.put_Completed(handler), () => operation.GetResults(), cancellation);
            try
            {
                KeyCredentialStatus status = result.get_Status();
                return (status, status == KeyCredentialStatus.Success ? new KeyCredential(result.get_Credential()) : null);
            }
            finally
            {
                Release(result);
            }
        }

        /// <summary>Waits for an operation that was started, and releases it.</summary>
        internal static async Task<T> WaitAsync<T>(object operation, Action<CompletedHandler> setCompleted, Func<T> getResults, CancellationToken cancellation)
        {
            try
            {
                IAsyncInfo info = (IAsyncInfo)operation;
                CompletedHandler handler = new();
                setCompleted(handler);
                AsyncStatus status;
                // The operation itself reports that it was cancelled. Until then, Windows may still show its window.
                await using (cancellation.Register(() => info.Cancel())) status = await handler.Completion;

                int error = status == AsyncStatus.Error ? info.get_ErrorCode() : 0;
                if (status == AsyncStatus.Canceled || error == Cancelled) throw new OperationCanceledException(cancellation);
                Marshal.ThrowExceptionForHR(error);
                return getResults();
            }
            finally
            {
                Release(operation);
            }
        }

        internal static IBuffer ToBuffer(byte[] value) => Buffers.CreateFromByteArray(value.Length, value);

        internal static byte[] ToArray(IBuffer buffer)
        {
            Buffers.CopyToByteArray(buffer, out int length, out IntPtr value);
            try
            {
                byte[] result = new byte[length];
                if (length > 0) Marshal.Copy(value, result, 0, length);
                return result;
            }
            finally
            {
                Marshal.FreeCoTaskMem(value);
            }
        }

        // Only for objects that belong to one call. The factories are shared with other threads, so the garbage collector releases them.
        internal static void Release(object comObject)
        {
            if (comObject != null && Marshal.IsComObject(comObject)) Marshal.ReleaseComObject(comObject);
        }

        private static T GetFactory<T>(string className) where T : class =>
            WithString(className, name =>
            {
                Marshal.ThrowExceptionForHR(RoGetActivationFactory(name, typeof(T).GUID, out object factory));
                return (T)factory;
            });

        private static T WithString<T>(string text, Func<IntPtr, T> call)
        {
            Marshal.ThrowExceptionForHR(WindowsCreateString(text, text.Length, out IntPtr handle));
            try
            {
                return call(handle);
            }
            finally
            {
                Marshal.ThrowExceptionForHR(WindowsDeleteString(handle));
            }
        }

        [DllImport("combase.dll", ExactSpelling = true), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int RoGetActivationFactory(IntPtr className, in Guid interfaceId, [MarshalAs(UnmanagedType.IUnknown)] out object factory);

        [DllImport("combase.dll", ExactSpelling = true, CharSet = CharSet.Unicode), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int WindowsCreateString(string text, int length, out IntPtr handle);

        [DllImport("combase.dll", ExactSpelling = true), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int WindowsDeleteString(IntPtr handle);

        /// <summary>Windows calls it on any thread. If the operation is already over, it does so while the handler is being set.</summary>
        internal sealed class CompletedHandler : ICompletedHandlerOfBoolean, ICompletedHandlerOfRetrievalResult, ICompletedHandlerOfOperationResult
        {
            private readonly TaskCompletionSource<AsyncStatus> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public Task<AsyncStatus> Completion => _completion.Task;

            public void Invoke(IntPtr asyncInfo, AsyncStatus asyncStatus) => _completion.TrySetResult(asyncStatus);
        }
    }

    /// <summary>A key in Windows Hello.</summary>
    [SupportedOSPlatform("windows")]
    internal sealed class KeyCredential(IKeyCredential key) : IDisposable
    {
        /// <summary>Lets Windows check the user and signs the data.</summary>
        public async Task<(KeyCredentialStatus Status, byte[] Signature)> RequestSignAsync(byte[] data, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            IBuffer input = KeyCredentials.ToBuffer(data);
            IKeyCredentialOperationResult result = null;
            IBuffer signature = null;
            try
            {
                IAsyncOperationOfOperationResult operation = key.RequestSignAsync(input);
                result = await KeyCredentials.WaitAsync(operation, handler => operation.put_Completed(handler), () => operation.GetResults(), cancellation);
                KeyCredentialStatus status = result.get_Status();
                if (status != KeyCredentialStatus.Success) return (status, null);

                signature = result.get_Result();
                return (status, KeyCredentials.ToArray(signature));
            }
            finally
            {
                KeyCredentials.Release(signature);
                KeyCredentials.Release(result);
                KeyCredentials.Release(input);
            }
        }

        public void Dispose() => KeyCredentials.Release(key);
    }
}
