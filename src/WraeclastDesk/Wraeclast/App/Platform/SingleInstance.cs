using System;
using System.Threading;

namespace Wraeclast.App.Platform;

internal sealed class SingleInstance : IDisposable
{
	private readonly Mutex _mutex;

	private readonly EventWaitHandle _signal;

	private RegisteredWaitHandle? _wait;

	public bool IsFirst { get; }

	public SingleInstance(string name)
	{
		_mutex = new Mutex(initiallyOwned: true, "Local\\" + name + ".Instance", out var createdNew);
		IsFirst = createdNew;
		_signal = new EventWaitHandle(initialState: false, EventResetMode.AutoReset, "Local\\" + name + ".Show");
	}

	public void SignalFirst()
	{
		_signal.Set();
	}

	public void OnSignal(Action action)
	{
		_wait = ThreadPool.RegisterWaitForSingleObject(_signal, delegate
		{
			action();
		}, null, -1, executeOnlyOnce: false);
	}

	public void Dispose()
	{
		_wait?.Unregister(null);
		_signal.Dispose();
		if (IsFirst)
		{
			_mutex.ReleaseMutex();
		}
		_mutex.Dispose();
	}
}
