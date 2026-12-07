using MerchantHooks.Api.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new()
    {
        Title = "MerchantHooks Delivery Engine",
        Version = "v1",
        Description = "Resilient webhook signing, replay protection, Polly retry, and dead-letter tracking for payment platforms."
    });
});
builder.Services.AddHttpClient("MerchantWebhookClient", client =>
{
    client.Timeout = TimeSpan.FromSeconds(10);
});
builder.Services.AddSingleton<WebhookDispatcher>();
builder.Services.AddHealthChecks();

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI();
app.MapControllers();
app.MapHealthChecks("/health");

app.Run();
