using System.Text;
using System.Text.Json;
using AiAvatar.Backend.Errors;
using AiAvatar.Backend.Infrastructure;
using AiAvatar.Backend.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace AiAvatar.Backend.Tests;

public sealed class ApiErrorTests
{
    [Fact]
    public async Task BindingRoutingAndDependencyFailuresReturnSafeProblemDetails()
    {
        var token = TestContext.Current.CancellationToken;
        var builder = WebApplication.CreateSlimBuilder();
        builder.Services.AddApiErrors();
        await using var app = builder.Build();
        app.Urls.Add("http://127.0.0.1:0");
        app.UseApiErrors();
        app.MapPost("/chat", (ChatRequest request) => Results.Ok(request));
        app.MapGet("/failure/{code:int}", (int code) => Fail(code));
        await app.StartAsync(token);
        using var client = new HttpClient(new HttpClientHandler { UseProxy = false })
        {
            BaseAddress = new Uri(Assert.Single(app.Urls)),
        };
        using var body = new StringContent("{bad", Encoding.UTF8, "application/json");
        await Check(await client.PostAsync("/chat", body, token), 400, "Invalid HTTP request.");
        await Check(await client.GetAsync("/missing", token), 404, "API route not found.");
        await Check(await client.GetAsync("/chat", token), 405, "Method not allowed.");
        await Check(await client.GetAsync("/failure/503", token), 503, "Model unavailable.");
        await Check(await client.GetAsync("/failure/504", token), 504, "Model timed out.");
        await Check(await client.GetAsync("/failure/500", token), 500, "An unexpected backend error occurred.");

        static IResult Fail(int code) => throw (code switch
        {
            503 => (Exception)new LocalDependencyUnavailableException("model", "Model unavailable.", "private diagnostic"),
            504 => new LocalDependencyTimeoutException("model", "Model timed out.", "private diagnostic"),
            _ => new InvalidOperationException("private diagnostic"),
        });

        async Task Check(HttpResponseMessage response, int status, string message)
        {
            using (response)
            {
                Assert.Equal(status, (int)response.StatusCode);
                Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
                using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
                var problem = json.RootElement;
                Assert.Equal(status, problem.GetProperty("status").GetInt32());
                Assert.StartsWith(message, problem.GetProperty("detail").GetString());
                Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("traceId").GetString()));
                Assert.False(problem.TryGetProperty("errors", out _));
                Assert.DoesNotContain("private diagnostic", problem.GetRawText());
            }
        }
    }
}
