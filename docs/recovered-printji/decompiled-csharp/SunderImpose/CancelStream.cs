using System;
using System.IO;
using System.Threading;

namespace SunderImpose;

internal sealed class CancelStream : Stream
{
	private readonly Stream _inner;

	private readonly CancellationToken _ct;

	public override bool CanRead => _inner.CanRead;

	public override bool CanSeek => _inner.CanSeek;

	public override bool CanWrite => _inner.CanWrite;

	public override long Length => _inner.Length;

	public override long Position
	{
		get
		{
			return _inner.Position;
		}
		set
		{
			_inner.Position = value;
		}
	}

	public CancelStream(Stream inner, CancellationToken ct)
	{
		_inner = inner;
		_ct = ct;
	}

	public override void Flush()
	{
		_inner.Flush();
	}

	public override int Read(byte[] buffer, int offset, int count)
	{
		return _inner.Read(buffer, offset, count);
	}

	public override long Seek(long offset, SeekOrigin origin)
	{
		return _inner.Seek(offset, origin);
	}

	public override void SetLength(long value)
	{
		_inner.SetLength(value);
	}

	public override void Write(byte[] buffer, int offset, int count)
	{
		_ct.ThrowIfCancellationRequested();
		_inner.Write(buffer, offset, count);
	}

	public override void Write(ReadOnlySpan<byte> buffer)
	{
		_ct.ThrowIfCancellationRequested();
		_inner.Write(buffer);
	}

	public override void WriteByte(byte value)
	{
		_ct.ThrowIfCancellationRequested();
		_inner.WriteByte(value);
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			_inner.Dispose();
		}
		base.Dispose(disposing);
	}
}
