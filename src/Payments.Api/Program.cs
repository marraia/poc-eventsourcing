using System.Text.Json.Serialization;
using Payments.Api.Endpoints;
using Payments.Api.Infrastructure;
using Payments.Application;
using Payments.Application.Abstractions;
using Payments.Infrastructure;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddApplication()
    .AddInfrastructure(builder.Configuration);

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IRequestContext, HttpRequestContext>();

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ExceptionToProblemDetailsHandler>();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddOpenApi();

var app = builder.Build();

app.UseExceptionHandler();
app.MapOpenApi();
app.MapScalarApiReference(); // UI em /scalar
app.MapGet("/", () => Results.Redirect("/scalar")).ExcludeFromDescription();
app.MapPaymentEndpoints(includeDemoRoutes: app.Environment.IsDevelopment());

app.Run();

public partial class Program;
