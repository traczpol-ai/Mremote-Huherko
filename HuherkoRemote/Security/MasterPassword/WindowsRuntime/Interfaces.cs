// Copyright (C) 2027 Huherko Remote contributors
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Runtime.InteropServices;

// The part of the Windows Runtime that Windows Hello needs, written from the metadata of Windows (%windir%\System32\WinMetadata).
// Names and order of the methods are those of the metadata, because the order is how they are called. Every interface begins with the
// three methods of IInspectable. Methods without parameters that are never called only keep the place of the original.
// WindowsRuntimeTests compares all of this with the metadata of the computer it runs on.
namespace HuherkoRemote.Security.MasterPassword.WindowsRuntime
{
    internal enum AsyncStatus
    {
        Started = 0,
        Completed = 1,
        Canceled = 2,
        Error = 3
    }

    internal enum KeyCredentialStatus
    {
        Success = 0,
        UnknownError = 1,
        NotFound = 2,
        UserCanceled = 3,
        UserPrefersPassword = 4,
        CredentialAlreadyExists = 5,
        SecurityDeviceLocked = 6,
        AlgorithmNotSupported = 7
    }

    internal enum KeyCredentialCreationOption
    {
        ReplaceExisting = 0,
        FailIfExists = 1
    }

    [ComImport, Guid("6AAC468B-0EF1-4CE0-8290-4106DA6A63B5"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IKeyCredentialManagerStatics
    {
        void GetIids();
        void GetRuntimeClassName();
        void GetTrustLevel();
        IAsyncOperationOfBoolean IsSupportedAsync();
        void RenewAttestationAsync();
        IAsyncOperationOfRetrievalResult RequestCreateAsync(IntPtr name, KeyCredentialCreationOption option);
        IAsyncOperationOfRetrievalResult OpenAsync(IntPtr name);
    }

    [ComImport, Guid("9585EF8D-457B-4847-B11A-FA960BBDB138"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IKeyCredential
    {
        void GetIids();
        void GetRuntimeClassName();
        void GetTrustLevel();
        void get_Name();
        void RetrievePublicKey();
        void RetrievePublicKey(int blobType);
        IAsyncOperationOfOperationResult RequestSignAsync(IBuffer data);
    }

    [ComImport, Guid("58CD7703-8D87-4249-9B58-F6598CC9644E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IKeyCredentialRetrievalResult
    {
        void GetIids();
        void GetRuntimeClassName();
        void GetTrustLevel();
        IKeyCredential get_Credential();
        KeyCredentialStatus get_Status();
    }

    [ComImport, Guid("F53786C1-5261-4CDD-976D-CC909AC71620"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IKeyCredentialOperationResult
    {
        void GetIids();
        void GetRuntimeClassName();
        void GetTrustLevel();
        IBuffer get_Result();
        KeyCredentialStatus get_Status();
    }

    /// <summary>Is only passed on: <see cref="ICryptographicBufferStatics"/> writes and reads it.</summary>
    [ComImport, Guid("905A0FE0-BC53-11DF-8C49-001E4FC686DA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IBuffer;

    [ComImport, Guid("320B7E22-3CB0-4CDF-8663-1D28910065EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface ICryptographicBufferStatics
    {
        void GetIids();
        void GetRuntimeClassName();
        void GetTrustLevel();
        void Compare();
        void GenerateRandom();
        void GenerateRandomNumber();
        IBuffer CreateFromByteArray(int length, [In, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] byte[] value);

        /// <param name="value">Has to be freed with <see cref="Marshal.FreeCoTaskMem"/>.</param>
        void CopyToByteArray(IBuffer buffer, out int length, out IntPtr value);
    }

    [ComImport, Guid("00000036-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAsyncInfo
    {
        void GetIids();
        void GetRuntimeClassName();
        void GetTrustLevel();
        void get_Id();
        void get_Status();
        int get_ErrorCode();
        void Cancel();
    }

    // IAsyncOperation<T> and its handler have another identifier for every T. It is computed from the identifiers of both, and
    // .NET cannot import a generic interface, so each T has its own.

    /// <summary>IAsyncOperation&lt;Boolean&gt;</summary>
    [ComImport, Guid("CDB5EFB3-5788-509D-9BE1-71CCB8A3362A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAsyncOperationOfBoolean
    {
        void GetIids();
        void GetRuntimeClassName();
        void GetTrustLevel();
        void put_Completed(ICompletedHandlerOfBoolean value);
        void get_Completed();
        [return: MarshalAs(UnmanagedType.U1)] bool GetResults();
    }

    /// <summary>IAsyncOperation&lt;KeyCredentialRetrievalResult&gt;</summary>
    [ComImport, Guid("89D0AD1E-BD4C-55B4-810E-BDDD4CEC7A2A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAsyncOperationOfRetrievalResult
    {
        void GetIids();
        void GetRuntimeClassName();
        void GetTrustLevel();
        void put_Completed(ICompletedHandlerOfRetrievalResult value);
        void get_Completed();
        IKeyCredentialRetrievalResult GetResults();
    }

    /// <summary>IAsyncOperation&lt;KeyCredentialOperationResult&gt;</summary>
    [ComImport, Guid("6576E5B3-9535-50D6-98F6-C67D6AACA2C5"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAsyncOperationOfOperationResult
    {
        void GetIids();
        void GetRuntimeClassName();
        void GetTrustLevel();
        void put_Completed(ICompletedHandlerOfOperationResult value);
        void get_Completed();
        IKeyCredentialOperationResult GetResults();
    }

    // Handlers come from IUnknown directly, so they do not have the methods of IInspectable.

    /// <summary>AsyncOperationCompletedHandler&lt;Boolean&gt;</summary>
    [ComImport, Guid("C1D3D1A2-AE17-5A5F-B5A2-BDCC8844889A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface ICompletedHandlerOfBoolean
    {
        void Invoke(IntPtr asyncInfo, AsyncStatus asyncStatus);
    }

    /// <summary>AsyncOperationCompletedHandler&lt;KeyCredentialRetrievalResult&gt;</summary>
    [ComImport, Guid("03EA60B1-A874-58CE-8E8E-FFF448B6733E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface ICompletedHandlerOfRetrievalResult
    {
        void Invoke(IntPtr asyncInfo, AsyncStatus asyncStatus);
    }

    /// <summary>AsyncOperationCompletedHandler&lt;KeyCredentialOperationResult&gt;</summary>
    [ComImport, Guid("39B4609A-0202-55FA-8005-6F83709E20F3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface ICompletedHandlerOfOperationResult
    {
        void Invoke(IntPtr asyncInfo, AsyncStatus asyncStatus);
    }
}
