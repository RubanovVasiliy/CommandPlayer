using CommandPlayer.Application.Contracts;
using CommandPlayer.Application.Services;
using CommandPlayer.Infrastructure.Handlers;
using CommandPlayer.Infrastructure.Hosting;
using CommandPlayer.Infrastructure.Repositories;
using CommandPlayer.Infrastructure.State;

// using CommandPlayer.Infrastructure.Logging;

var builder = WebApplication.CreateBuilder(args);

// SerilogConfig.Configure(builder);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddSingleton<ICommandsRepository, MockCommandsRepository>();
builder.Services.AddSingleton<ICommandHandler, TopCommandHandler>();
builder.Services.AddSingleton<ICommandHandler, LeftCommandHandler>();
builder.Services.AddSingleton<ICommandHandler, RightCommandHandler>();
builder.Services.AddSingleton<ICommandHandler, BottomCommandHandler>();

builder.Services.AddSingleton<IRuntimeStateStore, InMemoryRuntimeStateStore>();

builder.Services.AddSingleton<CommandHandlerResolver>();
builder.Services.AddSingleton<CommandPlayerService>();
builder.Services.AddHostedService<CommandTickWorker>();

builder.Services.AddHealthChecks();

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapHealthChecks("/health");

CommandPlayer.Web.Endpoints.JobEndpoints.Map(app);

app.Run();