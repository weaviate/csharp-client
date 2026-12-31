using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Options;
using Weaviate.Client.DependencyInjection;

namespace Weaviate.Client.Tests.Unit;

/// <summary>
/// Tests what happens when the first initialization of a client fails.
/// No test here reaches a gRPC server, so an attempt that gets the metadata still fails afterwards.
/// </summary>
public class TestClientInitialization
{
    /// <summary>
    /// Creates an uninitialized client that sends its REST requests to the given handler
    /// </summary>
    private static WeaviateClient CreateClient(HttpMessageHandler handler) =>
        new(
            new ClientConfiguration(
                GrpcPort: GetFreePort(),
                RetryPolicy: RetryPolicy.None,
                HttpMessageHandler: handler
            ),
            logger: null
        );

    /// <summary>
    /// Gets a port that nothing listens on
    /// </summary>
    private static ushort GetFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return (ushort)((IPEndPoint)listener.LocalEndpoint).Port;
    }

    /// <summary>
    /// Counts the requests and refuses them unless a response is set
    /// </summary>
    private sealed class UnreachableServer : HttpMessageHandler
    {
        private int _requests;

        public int Requests => Volatile.Read(ref _requests);

        public Task<HttpResponseMessage>? Response { get; set; }

        /// <inheritdoc/>
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Interlocked.Increment(ref _requests);
            return Response ?? throw new HttpRequestException("connection refused");
        }
    }

    /// <summary>
    /// Tests that the next call starts a new attempt after a failed one
    /// </summary>
    [Fact]
    public async Task FailedInitialization_NextCallTriesAgain()
    {
        var server = new UnreachableServer();
        using var client = CreateClient(server);

        await Assert.ThrowsAnyAsync<Exception>(() => client.InitializeAsync(Ct));
        Assert.Equal(1, server.Requests);
        Assert.False(client.IsInitialized);

        await Assert.ThrowsAnyAsync<Exception>(() => client.IsReady(Ct));
        Assert.Equal(2, server.Requests);
        Assert.False(client.IsInitialized);
    }

    /// <summary>
    /// Tests that calls made while an attempt is running wait for that attempt
    /// </summary>
    [Fact]
    public async Task ConcurrentCallsAfterFailure_ShareOneAttempt()
    {
        var server = new UnreachableServer();
        using var client = CreateClient(server);
        await Assert.ThrowsAnyAsync<Exception>(() => client.InitializeAsync(Ct));

        var response = new TaskCompletionSource<HttpResponseMessage>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        server.Response = response.Task;

        using var start = new Barrier(8);
        var calls = await Task.WhenAll(
            Enumerable
                .Range(0, start.ParticipantCount)
                .Select(_ =>
                    Task.Factory.StartNew(
                        () =>
                        {
                            start.SignalAndWait(Ct);
                            return client.InitializeAsync(Ct);
                        },
                        Ct,
                        TaskCreationOptions.LongRunning,
                        TaskScheduler.Default
                    )
                )
        );

        Assert.All(calls, call => Assert.Same(calls[0], call));
        Assert.Equal(2, server.Requests);

        response.SetException(new HttpRequestException("connection refused"));
        await Assert.ThrowsAnyAsync<Exception>(() => calls[0]);
    }

    /// <summary>
    /// Tests that a disposed client does not connect again
    /// </summary>
    [Fact]
    public async Task FailedInitialization_DisposedClientDoesNotTryAgain()
    {
        var server = new UnreachableServer();
        var client = CreateClient(server);
        await Assert.ThrowsAnyAsync<Exception>(() => client.InitializeAsync(Ct));

        client.Dispose();

        await Assert.ThrowsAnyAsync<Exception>(() => client.InitializeAsync(Ct));
        Assert.Equal(1, server.Requests);
    }

    /// <summary>
    /// Tests that a client created from options reaches a server that was started after the first call
    /// </summary>
    [Fact]
    public async Task ClientFromOptions_ReachesServerStartedAfterFirstCall()
    {
        var port = GetFreePort();
        using var client = new WeaviateClient(
            Options.Create(
                new WeaviateOptions
                {
                    RestPort = port,
                    GrpcPort = GetFreePort(),
                    RetryPolicy = RetryPolicy.None,
                }
            )
        );
        await Assert.ThrowsAnyAsync<Exception>(() => client.IsReady(Ct));
        Assert.Null(client.Meta);

        using var server = new HttpListener();
        server.Prefixes.Add($"http://localhost:{port}/");
        server.Start();
        var serving = Task.Run(
            async () =>
            {
                var context = await server.GetContextAsync();
                context.Response.ContentType = "application/json";
                await context.Response.OutputStream.WriteAsync(
                    Encoding.UTF8.GetBytes("""{"hostname":"localhost","version":"1.37.0"}"""),
                    Ct
                );
                context.Response.Close();
            },
            Ct
        );

        await Assert.ThrowsAnyAsync<Exception>(() => client.IsReady(Ct));
        await serving.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        Assert.Equal(new Version(1, 37, 0), client.WeaviateVersion);
    }

    /// <summary>
    /// Gets the cancellation token of the running test
    /// </summary>
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
}
