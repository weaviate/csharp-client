namespace Weaviate.Client.Tests.Integration;

/// <summary>
/// The client tests class
/// </summary>
/// <seealso cref="IntegrationTests"/>
[Collection("ClientTests")]
public partial class ClientTests : IntegrationTests
{
    /// <summary>
    /// Tests that connect to local
    /// </summary>
    [Fact]
    public async Task ConnectToLocal()
    {
        var client = await Connect.Local(restPort: RestPort, grpcPort: GrpcPort);

        var ex = await Record.ExceptionAsync(async () =>
            await client
                .Collections.List(TestContext.Current.CancellationToken)
                .ToListAsync(TestContext.Current.CancellationToken)
                .AsTask()
        );
        Assert.Null(ex);
    }

    /// <summary>
    /// Tests that a client whose first initialization fails can be used once the server is reachable
    /// </summary>
    [Fact]
    public async Task FailedInitialization_NextCallSucceeds()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = new WeaviateClient(
            new ClientConfiguration(
                RestPort: RestPort,
                GrpcPort: GrpcPort,
                RetryPolicy: RetryPolicy.None,
                HttpMessageHandler: new FailFirstRequestHandler()
            ),
            logger: null
        );

        await Assert.ThrowsAnyAsync<Exception>(() => client.IsReady(ct));
        Assert.False(client.IsInitialized);

        Assert.True(await client.IsReady(ct));
        Assert.True(client.IsInitialized);
    }

    /// <summary>
    /// Fails the first request and sends the others to the server
    /// </summary>
    private sealed class FailFirstRequestHandler() : DelegatingHandler(new HttpClientHandler())
    {
        private int _requests;

        /// <inheritdoc/>
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) =>
            Interlocked.Increment(ref _requests) == 1
                ? throw new HttpRequestException("connection refused")
                : base.SendAsync(request, cancellationToken);
    }

    /// <summary>
    /// Tests that connect to cloud
    /// </summary>
    [Fact]
    public async Task ConnectToCloud()
    {
        var WCS_HOST = "piblpmmdsiknacjnm1ltla.c1.europe-west3.gcp.weaviate.cloud";
        var WCS_CREDS = Environment.GetEnvironmentVariable("WCS_KEY");
        if (string.IsNullOrEmpty(WCS_CREDS))
        {
            Assert.Skip("WCS_KEY is not set");
        }

        var ct = TestContext.Current.CancellationToken;
        var client = await Connect.Cloud(WCS_HOST, WCS_CREDS);

        Exception? lastEx = null;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (attempt > 0)
                await Task.Delay(TimeSpan.FromSeconds(2 << attempt), ct);

            lastEx = await Record.ExceptionAsync(async () =>
                await client.Collections.List(ct).ToListAsync(ct)
            );

            if (lastEx is null)
                break;
        }
        Assert.Null(lastEx);
    }

    /// <summary>
    /// Tests that test meta
    /// </summary>
    [Fact]
    public async Task TestMeta()
    {
        var client = await Connect.Local(restPort: RestPort, grpcPort: GrpcPort);
        var meta = await client.GetMeta(TestContext.Current.CancellationToken);

        // ip is different depending on the environment
        Assert.Contains(
            RestPort.ToString(System.Globalization.CultureInfo.InvariantCulture),
            meta.Hostname
        );
        Assert.Contains("http://", meta.Hostname);
    }

    /// <summary>
    /// Tests that test nodes minimal
    /// </summary>
    [Fact]
    public async Task TestNodesMinimal()
    {
        var nodesMinimal = await _weaviate.Cluster.Nodes.List(
            cancellationToken: TestContext.Current.CancellationToken
        );

        // ip is different depending on the environment
        Assert.Single(nodesMinimal);
        var node = nodesMinimal[0];
        Assert.NotNull(node);
        Assert.NotNull(node.GitHash);
        Assert.NotNull(node.Name);
        Assert.NotNull(node.Version);
    }

    /// <summary>
    /// Tests that test nodes list verbose
    /// </summary>
    [Fact]
    public async Task TestNodesListVerbose()
    {
        var nodesVerbose = await _weaviate.Cluster.Nodes.ListVerbose(
            cancellationToken: TestContext.Current.CancellationToken
        );
        Assert.Single(nodesVerbose);
        var nodeV = nodesVerbose[0];
        Assert.NotNull(nodeV);
        Assert.NotNull(nodeV.GitHash);
        Assert.NotNull(nodeV.Name);
        Assert.NotNull(nodeV.Version);
        // additional verbose options
        Assert.NotNull(nodeV.Shards);
    }

    /// <summary>
    /// Tests that test nodes list verbose with collection
    /// </summary>
    [Fact]
    public async Task TestNodesListVerboseWithCollection()
    {
        var collectionName = "TestNodesListVerboseWithCollection";
        var collection = await CollectionFactory(collectionName);

        var nodesVerbose = await _weaviate.Cluster.Nodes.ListVerbose(
            collection.Name,
            cancellationToken: TestContext.Current.CancellationToken
        );
        Assert.Single(nodesVerbose);
        var nodeV = nodesVerbose[0];
        Assert.NotNull(nodeV);
        Assert.NotNull(nodeV.GitHash);
        Assert.NotNull(nodeV.Name);
        Assert.NotNull(nodeV.Version);
        // additional verbose options
        Assert.NotNull(nodeV.Shards);
    }
}
