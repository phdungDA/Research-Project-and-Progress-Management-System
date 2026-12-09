using System.Net;
using System.Text.Json;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Rpms.Api.ErrorHandling;
using Rpms.Application.Common;
using Rpms.Domain;

namespace Rpms.Tests.Shared;

public class ExceptionHandlerTests
{
    private const string SecretDetail = "do-not-leak-this-detail";

    private static Exception Throw(string path) => path switch
    {
        "/business" => new BusinessRuleException(ErrorCodes.BudgetExceeded, "Approved budget exceeds the requested budget."),
        "/forbidden" => new ForbiddenException("Not your record."),
        "/not-pi" => new ForbiddenException("Not the PI.", ErrorCodes.NotProjectPi),
        "/not-found" => new NotFoundException("Proposal", 99),
        "/state" => new StateTransitionException("Cannot submit a CLOSED call."),
        "/coi" => new StateTransitionException("Confirm no conflict of interest first.", ErrorCodes.CoiNotConfirmed),
        "/concurrency" => new DbUpdateConcurrencyException("stale"),
        "/validation" => new ValidationException([new ValidationFailure("Items[0].UnitCost", "must be greater than 0")]),
        "/xml" => new XmlSchemaValidationException([new XmlValidationError(13, 17, "bad value")]),
        _ => new InvalidOperationException(SecretDetail),
    };

    private static async Task<(HttpResponseMessage Response, JsonElement Body)> CallAsync(string path)
    {
        using var host = await new HostBuilder()
            .ConfigureWebHost(web => web
                .UseTestServer()
                .ConfigureServices(services =>
                {
                    services.AddLogging();
                    services.AddRpmsErrorHandling();
                })
                .Configure(app =>
                {
                    app.UseExceptionHandler();
                    app.Run(context => throw Throw(context.Request.Path));
                }))
            .StartAsync();

        var response = await host.GetTestClient().GetAsync(path);
        var text = await response.Content.ReadAsStringAsync();
        return (response, JsonDocument.Parse(text).RootElement.Clone());
    }

    [Theory]
    [InlineData("/business", 422, ErrorCodes.BudgetExceeded)]
    [InlineData("/forbidden", 403, ErrorCodes.ForbiddenResource)]
    [InlineData("/not-pi", 403, ErrorCodes.NotProjectPi)]
    [InlineData("/not-found", 404, ErrorCodes.NotFound)]
    [InlineData("/state", 409, ErrorCodes.InvalidStateTransition)]
    [InlineData("/coi", 409, ErrorCodes.CoiNotConfirmed)]
    [InlineData("/concurrency", 409, ErrorCodes.ConcurrencyConflict)]
    [InlineData("/validation", 400, ErrorCodes.Validation)]
    [InlineData("/xml", 400, ErrorCodes.XmlSchemaInvalid)]
    public async Task Exception_becomes_problem_details_with_status_error_code_and_trace_id(string path, int status, string errorCode)
    {
        var (response, body) = await CallAsync(path);

        Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(status, body.GetProperty("status").GetInt32());
        Assert.Equal(errorCode, body.GetProperty("errorCode").GetString());
        Assert.False(string.IsNullOrEmpty(body.GetProperty("traceId").GetString()));
        Assert.Equal(path, body.GetProperty("instance").GetString());
    }

    [Fact]
    public async Task Validation_errors_are_listed_per_field_in_camel_case()
    {
        var (_, body) = await CallAsync("/validation");

        var messages = body.GetProperty("errors").GetProperty("items[0].unitCost").EnumerateArray().Select(e => e.GetString());
        Assert.Contains("must be greater than 0", messages);
    }

    [Fact]
    public async Task Xml_errors_carry_line_column_and_message()
    {
        var (_, body) = await CallAsync("/xml");

        var error = body.GetProperty("errors")[0];
        Assert.Equal(13, error.GetProperty("line").GetInt32());
        Assert.Equal(17, error.GetProperty("column").GetInt32());
        Assert.Equal("bad value", error.GetProperty("message").GetString());
    }

    [Fact]
    public async Task Unexpected_exception_returns_500_without_leaking_details()
    {
        var (response, body) = await CallAsync("/boom");
        var raw = body.GetRawText();

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.False(string.IsNullOrEmpty(body.GetProperty("traceId").GetString()));
        Assert.DoesNotContain(SecretDetail, raw, StringComparison.Ordinal);
        Assert.DoesNotContain("InvalidOperationException", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("   at ", raw, StringComparison.Ordinal);
    }
}
