using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;

namespace Evently.Api.UnitTests.Middleware;

internal sealed class TestHttpResponseFeature : IHttpResponseFeature
{
    private readonly List<(Func<object, Task> Callback, object State)> _onStarting = [];

    public int StatusCode { get; set; } = StatusCodes.Status200OK;
    public string? ReasonPhrase { get; set; }
    public IHeaderDictionary Headers { get; set; } = new HeaderDictionary();
    public Stream Body { get; set; } = new MemoryStream();
    public bool HasStarted { get; private set; }

    public void OnStarting(Func<object, Task> callback, object state) =>
        _onStarting.Add((callback, state));

    public void OnCompleted(Func<object, Task> callback, object state)
    {
        // Not needed for response header tests.
    }

    public async Task FireOnStartingAsync()
    {
        HasStarted = true;
        foreach ((Func<object, Task> callback, object state) in _onStarting)
        {
            await callback(state);
        }
    }
}
