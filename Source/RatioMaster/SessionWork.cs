using System;
using System.Threading;
using System.Threading.Tasks;

namespace RatioMaster;

// The form owns this object on the UI thread. Stop drains both the request queue and listener.
internal sealed class SessionWork
{
	private readonly CancellationTokenSource cancellation = new();
	private Task requests = Task.CompletedTask;
	private Task listener = Task.CompletedTask;
	private Task stopping;

	public bool IsStopping => stopping != null;
	public bool IsBusy => !requests.IsCompleted;
	public bool IsListening => !listener.IsCompleted;

	public void StartListener(Action<CancellationToken> accept)
	{
		if (!IsStopping && !IsListening)
		{
			listener = Task.Run(() => accept(cancellation.Token));
		}
	}

	public void Queue(Func<CancellationToken, Task> request)
	{
		if (!IsStopping)
		{
			requests = RunAfterAsync(requests, request);
		}
	}

	private async Task RunAfterAsync(Task previous, Func<CancellationToken, Task> request)
	{
		// Publish the task before any callback can request a stop.
		await Task.Yield();
		await previous;
		if (!cancellation.IsCancellationRequested)
		{
			await request(cancellation.Token);
		}
	}

	public Task StopAsync(Func<CancellationToken, Task> notify = null) => stopping ??= DrainAsync(notify);

	private async Task DrainAsync(Func<CancellationToken, Task> notify)
	{
		try
		{
			Task cancelled = cancellation.CancelAsync();
			await Task.WhenAll(cancelled, requests, listener);
			if (notify != null)
			{
				using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
				await notify(deadline.Token);
			}
		}
		finally
		{
			cancellation.Dispose();
		}
	}
}
