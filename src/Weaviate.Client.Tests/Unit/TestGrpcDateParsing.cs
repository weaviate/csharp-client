using Google.Protobuf;
using Weaviate.Client.Models;

namespace Weaviate.Client.Tests.Unit;

/// <summary>
/// Runs alone because the tests change the process-wide local time zone
/// </summary>
[CollectionDefinition("TestGrpcDateParsing", DisableParallelization = true)]
public class GrpcDateParsingCollection { }

/// <summary>
/// Tests that dates read over gRPC don't depend on the host's time zone
/// </summary>
[Collection("TestGrpcDateParsing")]
public class GrpcDateParsingTests : IDisposable
{
    private readonly string? _originalTimeZone = Environment.GetEnvironmentVariable("TZ");

    public void Dispose() => SetLocalTimeZone(_originalTimeZone);

    // .NET reads TZ on Linux and macOS only. On Windows the tests use the machine's time zone.
    private static void SetLocalTimeZone(string? id)
    {
        Environment.SetEnvironmentVariable("TZ", id);
        TimeZoneInfo.ClearCachedData();
    }

    private static readonly DateTime Expected = new(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc);

    private static WeaviateResult BuildResult(string field)
    {
        var json = $$"""
            {
                "results": [
                    {
                        "metadata": { "id": "02c8d66d-d314-4b9c-ab2e-4d5daa9e55ae" },
                        "properties": { "nonRefProps": { "fields": { "date": {{field}} } } }
                    }
                ]
            }
            """;

        return JsonParser.Default.Parse<Grpc.Protobuf.V1.SearchReply>(json);
    }

    private static void AssertExpected(object? value)
    {
        var date = Assert.IsType<DateTime>(value);
        Assert.Equal(Expected, date);
        Assert.Equal(DateTimeKind.Utc, date.Kind);
    }

    [Theory]
    [InlineData("UTC", "2026-10-01T12:00:00Z")]
    [InlineData("America/New_York", "2026-10-01T12:00:00Z")]
    [InlineData("Asia/Tokyo", "2026-10-01T12:00:00Z")]
    [InlineData("America/New_York", "2026-10-01T09:00:00-03:00")]
    public void Date_IsReadAsUtc_InAnyHostTimeZone(string timeZone, string value)
    {
        SetLocalTimeZone(timeZone);

        var result = BuildResult($$"""{ "dateValue": "{{value}}" }""");

        AssertExpected(Assert.Single(result.Objects).Properties["date"]);
    }

    [Theory]
    [InlineData("UTC")]
    [InlineData("America/New_York")]
    [InlineData("Asia/Tokyo")]
    public void DateArray_IsReadAsUtc_InAnyHostTimeZone(string timeZone)
    {
        SetLocalTimeZone(timeZone);

        var result = BuildResult(
            """
            {
                "listValue": {
                    "dateValues": {
                        "values": ["2026-10-01T12:00:00Z", "2026-10-01T09:00:00-03:00"]
                    }
                }
            }
            """
        );

        var dates = Assert.IsType<DateTime[]>(Assert.Single(result.Objects).Properties["date"]);
        Assert.Equal(2, dates.Length);
        Assert.All(dates, d => AssertExpected(d));
    }
}
