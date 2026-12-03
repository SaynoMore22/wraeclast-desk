using System.Collections.Generic;
using System.Threading;

namespace Wraeclast.App.Web;

internal sealed class Events
{
	private readonly List<Bridge> _bridges = new List<Bridge>();

	private readonly SynchronizationContext _ui;

	public Events(SynchronizationContext ui)
	{
		_ui = ui;
	}

	public void Add(Bridge bridge)
	{
		_bridges.Add(bridge);
	}

	public void Remove(Bridge bridge)
	{
		_bridges.Remove(bridge);
	}

	public void Emit(string name, object? data)
	{
		_ui.Post(delegate
		{
			Bridge[] array = _bridges.ToArray();
			for (int i = 0; i < array.Length; i++)
			{
				array[i].Emit(name, data);
			}
		}, null);
	}
}
