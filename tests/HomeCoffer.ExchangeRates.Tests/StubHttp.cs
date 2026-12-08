using System.Net;

namespace HomeCoffer.ExchangeRates.Tests;

/// <summary>Answers each request from a map of address → JSON body; anything else is 404, or throws when asked to.</summary>
internal sealed class StubHttp : HttpMessageHandler
{
    private readonly Dictionary<string, string> _bodies = [];

    public List<Uri> Asked { get; } = [];

    public bool Offline { get; set; }

    public StubHttp Answer(string address, string body)
    {
        _bodies[address] = body;
        return this;
    }

    public HttpClient Client() => new(this);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Asked.Add(request.RequestUri!);
        if (Offline)
        {
            throw new HttpRequestException("offline");
        }

        return Task.FromResult(_bodies.TryGetValue(request.RequestUri!.ToString(), out var body)
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) }
            : new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}
