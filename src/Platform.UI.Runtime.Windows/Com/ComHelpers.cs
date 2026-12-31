// The MIT License (MIT)

// Copyright (c) .NET Foundation and Contributors
//
// All rights reserved.
//
// Permission is hereby granted, free of charge, to any person obtaining a copy
// of this software and associated documentation files (the "Software"), to deal
// in the Software without restriction, including without limitation the rights
// to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
// copies of the Software, and to permit persons to whom the Software is
// furnished to do so, subject to the following conditions:
//
// The above copyright notice and this permission notice shall be included in all
// copies or substantial portions of the Software.
//
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
// AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
// SOFTWARE.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using System.Runtime.InteropServices;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;

namespace Windows.Win32;

/// <summary>
///  Gives managed objects to COM.
/// </summary>
internal static unsafe partial class ComHelpers
{
	/// <summary>
	///  Gets a pointer for the specified <typeparamref name="T"/> for the given <paramref name="object"/>. Throws if
	///  the desired pointer can not be obtained.
	/// </summary>
	internal static ComScope<T> GetComScope<T>(object @object) where T : unmanaged, IComIID
	{
		var scope = TryGetComScope<T>(@object, out HRESULT hr);
		hr.ThrowOnFailure();
		return scope;
	}

	/// <summary>
	///  Attempts to get a pointer for the specified <typeparamref name="T"/> for the given <paramref name="object"/>.
	/// </summary>
	internal static ComScope<T> TryGetComScope<T>(object @object, out HRESULT hr) where T : unmanaged, IComIID
	{
		// The runtime's own COM support makes the wrapper: the interfaces CsWin32 generates for managed classes have the
		// attributes it needs.
		var unknown = (IUnknown*)Marshal.GetIUnknownForObject(@object);
		void* result;
		hr = unknown->QueryInterface(IID.Get<T>(), &result);
		unknown->Release();
		return new((T*)(hr.Succeeded ? result : null));
	}
}
