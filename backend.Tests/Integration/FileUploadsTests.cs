using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Backend.Forms;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace Backend.Tests.Integration;

[Collection("Integration")]
public class FileUploadsTests
{
    private readonly IntegrationTestFactory _factory;

    public FileUploadsTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    private sealed class UploadResponse
    {
        public string FileName { get; set; } = string.Empty;
        public string FileUrl { get; set; } = string.Empty;
        public long FileSize { get; set; }
    }

    [Theory]
    [InlineData("brief.txt", "text/plain", ".txt")]
    [InlineData("brief.PPTX", "application/vnd.openxmlformats-officedocument.presentationml.presentation", null)]
    [InlineData("brief.key", "application/vnd.apple.keynote", null)]
    [InlineData("brief.heic", "image/heic", null)]
    [InlineData("brief.svg", "image/svg+xml", null)]
    [InlineData("brief.mp4", "video/mp4", null)]
    [InlineData("brief.7z", "application/x-7z-compressed", null)]
    public async Task UploadAndDownloadFile_RoundTripsContent(string fileName, string contentType, string? acceptedFileTypes)
    {
        var (_, token) = await _factory.SeedUserAsync();
        using var client = _factory.CreateAuthenticatedClient(token);

        var fileFieldId = "file-1";
        var fieldsJson = JsonSerializer.Serialize(new[]
        {
            new
            {
                id = fileFieldId,
                type = "file",
                label = "Attachment",
                required = false,
                acceptedFileTypes,
                maxFileSizeMB = 10
            }
        });

        var createDto = new CreateFormDto
        {
            Name = "Upload Form",
            FieldsJson = fieldsJson,
            IsActive = true
        };

        var createResponse = await client.PostAsJsonAsync("/api/forms", createDto);
        createResponse.EnsureSuccessStatusCode();
        var created = await createResponse.Content.ReadFromJsonAsync<FormDetailDto>();
        Assert.NotNull(created);

        var fileBytes = Encoding.UTF8.GetBytes("hello upload");
        using var formContent = new MultipartFormDataContent();
        using var fileContent = new ByteArrayContent(fileBytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        formContent.Add(fileContent, "file", fileName);
        formContent.Add(new StringContent(fileFieldId), "fieldId");

        var uploadResponse = await client.PostAsync($"/api/f/{created!.PublicId}/upload", formContent);
        Assert.Equal(HttpStatusCode.OK, uploadResponse.StatusCode);

        var upload = await uploadResponse.Content.ReadFromJsonAsync<UploadResponse>();
        Assert.NotNull(upload);
        Assert.Equal(fileName, upload!.FileName);
        Assert.Contains("/api/files/", upload.FileUrl);

        var downloadResponse = await client.GetAsync(upload.FileUrl);
        Assert.Equal(HttpStatusCode.OK, downloadResponse.StatusCode);

        var downloaded = await downloadResponse.Content.ReadAsByteArrayAsync();
        Assert.Equal(fileBytes, downloaded);
        Assert.Equal(contentType, downloadResponse.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", downloadResponse.Content.Headers.ContentDisposition?.DispositionType);
    }

    [Fact]
    public async Task UploadFile_Rejects_WhenExceedingFieldMaxSize()
    {
        var (_, token) = await _factory.SeedUserAsync();
        using var client = _factory.CreateAuthenticatedClient(token);

        var fileFieldId = "file-1";
        var fieldsJson = JsonSerializer.Serialize(new[]
        {
            new
            {
                id = fileFieldId,
                type = "file",
                label = "Attachment",
                required = false,
                acceptedFileTypes = ".txt",
                maxFileSizeMB = 1
            }
        });

        var createDto = new CreateFormDto
        {
            Name = "Upload Form",
            FieldsJson = fieldsJson,
            IsActive = true
        };

        var createResponse = await client.PostAsJsonAsync("/api/forms", createDto);
        createResponse.EnsureSuccessStatusCode();
        var created = await createResponse.Content.ReadFromJsonAsync<FormDetailDto>();
        Assert.NotNull(created);

        var fileBytes = new byte[2 * 1024 * 1024];
        using var formContent = new MultipartFormDataContent();
        using var fileContent = new ByteArrayContent(fileBytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        formContent.Add(fileContent, "file", "large.txt");
        formContent.Add(new StringContent(fileFieldId), "fieldId");

        var uploadResponse = await client.PostAsync($"/api/f/{created!.PublicId}/upload", formContent);
        Assert.Equal(HttpStatusCode.BadRequest, uploadResponse.StatusCode);
    }

    [Theory]
    [InlineData(0, HttpStatusCode.OK)]
    [InlineData(1, HttpStatusCode.BadRequest)]
    public async Task UploadFile_Enforces100MbLimitUsingKestrel(int extraBytes, HttpStatusCode expectedStatus)
    {
        var (_, token) = await _factory.SeedUserAsync();
        await using var uploadFactory = _factory.WithWebHostBuilder(builder => builder.UseUrls("http://127.0.0.1:0"));
        uploadFactory.UseKestrel();
        using var client = uploadFactory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var fileFieldId = "file-1";
        var fieldsJson = JsonSerializer.Serialize(new[]
        {
            new
            {
                id = fileFieldId,
                type = "file",
                label = "Attachment",
                required = false,
                acceptedFileTypes = ".txt",
                maxFileSizeMB = 100
            }
        });

        var createDto = new CreateFormDto
        {
            Name = "Upload Form",
            FieldsJson = fieldsJson,
            IsActive = true
        };

        var createResponse = await client.PostAsJsonAsync("/api/forms", createDto);
        createResponse.EnsureSuccessStatusCode();
        var created = await createResponse.Content.ReadFromJsonAsync<FormDetailDto>();
        Assert.NotNull(created);

        var fileBytes = new byte[100 * 1024 * 1024 + extraBytes];
        using var formContent = new MultipartFormDataContent();
        using var fileContent = new ByteArrayContent(fileBytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        formContent.Add(fileContent, "file", "big.txt");
        formContent.Add(new StringContent(fileFieldId), "fieldId");

        var uploadResponse = await client.PostAsync($"/api/f/{created!.PublicId}/upload", formContent);
        Assert.Equal(expectedStatus, uploadResponse.StatusCode);
        if (expectedStatus == HttpStatusCode.OK)
        {
            var upload = await uploadResponse.Content.ReadFromJsonAsync<UploadResponse>();
            Assert.NotNull(upload);
            Assert.Equal(fileBytes.LongLength, upload.FileSize);
        }
    }
}
