using AiAvatar.Backend.Services.LocalModel;

namespace AiAvatar.Backend.Endpoints;

public static class HealthEndpoints
{
    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/health", (IChatDecisionGenerator model) =>
        {
            var modelStatus = model.GetModelStatus();

            return Results.Ok(new
            {
                backend = "ok",
                database = "sqlite",
                chatProvider = "LLamaSharp",
                modelReachable = true,
                modelInstalled = modelStatus.ModelName is not null,
                modelName = modelStatus.ModelName,
                modelMessage = modelStatus.Message,
            });
        });

        return endpoints;
    }
}
