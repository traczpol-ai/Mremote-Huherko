// VncSharp - .NET VNC Client Library
// Copyright (C) 2008 David Humphrey
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program; if not, write to the Free Software
// Foundation, Inc., 59 Temple Place, Suite 330, Boston, MA  02111-1307  USA
//
// Changed for Huherko Remote on 2026-12-25: VncInvalidDataException is new.

using System;

namespace VncSharpCore
{
	public class VncProtocolException : ApplicationException
	{
		public VncProtocolException()
		{
		}

		public VncProtocolException(string message) : base(message)
		{
		}
		
		public VncProtocolException(string message, Exception inner) : base(message, inner)
		{
		}
	}

	/// <summary>
	/// The server sent data that cannot be right, such as a rectangle outside of its own screen. What follows in the stream
	/// cannot be trusted either, so the connection has to end.
	/// </summary>
	public sealed class VncInvalidDataException : VncProtocolException
	{
		public VncInvalidDataException(string message) : base(message)
		{
		}
	}
}