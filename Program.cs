
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Options;
using Scalar.AspNetCore;
using Smartsystem.Data;
using Smartsystem.Services;

var builder = WebApplication.CreateBuilder(args);

// Configure Kestrel request body limit (160 MB)
builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestBodySize = 160 * 1024 * 1024;
});

var uploadSettings = builder.Configuration
    .GetSection(UploadSettings.SectionName)
    .Get<UploadSettings>() ?? new UploadSettings();

uploadSettings.Validate();

var processingSettings = builder.Configuration
    .GetSection(ProcessingSettings.SectionName)
    .Get<ProcessingSettings>();

// Register controllers
builder.Services.AddControllers();

// Upload settings
builder.Services
    .AddOptions<UploadSettings>()
    .Bind(builder.Configuration.GetSection(UploadSettings.SectionName))
    .Validate(settings => settings.MaxFileSizeMB > 0,
        "UploadSettings:MaxFileSizeMB must be a positive number.")
    .ValidateOnStart();

// Processing settings
builder.Services
    .AddOptions<ProcessingSettings>()
    .Bind(builder.Configuration.GetSection(ProcessingSettings.SectionName))
    .Validate(settings =>
    {
        try
        {
            settings.Validate();
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }, "Processing settings are invalid.")
    .ValidateOnStart();

// Multipart form upload limit
builder.Services.Configure<FormOptions>(options =>
    options.MultipartBodyLengthLimit = uploadSettings.MaxFileSizeBytes);

// SQL Server database
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection")
    )
);

// Application services
builder.Services.AddScoped<IMediaUploadService, MediaUploadService>();
builder.Services.AddScoped<ITranscriptService, TranscriptService>();
builder.Services.AddScoped<ITranscriptDocumentService, TranscriptDocumentService>();
builder.Services.AddScoped<IProcessingJobService, ProcessingJobService>();

// Python transcription worker HTTP client
builder.Services.AddHttpClient<
    ITranscriptionProcessorClient,
    LocalTranscriptionProcessorClient>((serviceProvider, client) =>
{
    var settings = serviceProvider
        .GetRequiredService<IOptions<ProcessingSettings>>()
        .Value;

    client.BaseAddress = new Uri(settings.ProcessorBaseUrl);
    client.Timeout = Timeout.InfiniteTimeSpan;
});

builder.Services.AddHostedService<ProcessingJobWorker>();

// OpenAPI
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();

var app = builder.Build();

// Development API documentation
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.UseHttpsRedirection();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthorization();

app.MapControllers();

app.Run();
