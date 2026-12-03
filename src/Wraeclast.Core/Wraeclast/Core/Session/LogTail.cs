using System;
using System.IO;
using System.Text;
using System.Threading;

namespace Wraeclast.Core.Session;

public sealed class LogTail : IDisposable
{
	private readonly string _path;

	private readonly Action<string> _onLine;

	private readonly Timer _timer;

	private readonly object _gate = new object();

	private readonly StringBuilder _partial = new StringBuilder();

	private long _position = -1L;

	private bool _disposed;

	public long BacklogBytes { get; }

	public LogTail(string path, Action<string> onLine, long backlogBytes = 4194304L, TimeSpan? interval = null)
	{
		_path = path;
		_onLine = onLine;
		BacklogBytes = backlogBytes;
		TimeSpan period = interval ?? TimeSpan.FromSeconds(1.0);
		_timer = new Timer(delegate
		{
			Poll();
		}, null, TimeSpan.Zero, period);
	}

	public void Poll()
	{
		lock (_gate)
		{
			if (_disposed)
			{
				return;
			}
			try
			{
				using FileStream fileStream = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
				if (_position < 0 || fileStream.Length < _position)
				{
					_position = Math.Max(0L, fileStream.Length - BacklogBytes);
					_partial.Clear();
					if (_position > 0)
					{
						SkipToNextLine(fileStream);
					}
				}
				if (fileStream.Length != _position)
				{
					fileStream.Position = _position;
					byte[] array = new byte[fileStream.Length - _position];
					int num = fileStream.ReadAtLeast(array, array.Length, throwOnEndOfStream: false);
					_position += num;
					Emit(Encoding.UTF8.GetString(array, 0, num));
				}
			}
			catch (IOException)
			{
			}
			catch (UnauthorizedAccessException)
			{
			}
		}
	}

	private void SkipToNextLine(FileStream stream)
	{
		stream.Position = _position;
		int num;
		while ((num = stream.ReadByte()) >= 0)
		{
			_position++;
			if (num == 10)
			{
				break;
			}
		}
	}

	private void Emit(string chunk)
	{
		_partial.Append(chunk);
		string text = _partial.ToString();
		int num = text.LastIndexOf('\n');
		if (num < 0)
		{
			return;
		}
		_partial.Clear().Append(text, num + 1, text.Length - num - 1);
		string[] array = text.Substring(0, num).Split('\n');
		for (int i = 0; i < array.Length; i++)
		{
			string text2 = array[i].TrimEnd('\r');
			if (text2.Length > 0)
			{
				_onLine(text2);
			}
		}
	}

	public void Dispose()
	{
		lock (_gate)
		{
			_disposed = true;
		}
		_timer.Dispose();
	}
}
