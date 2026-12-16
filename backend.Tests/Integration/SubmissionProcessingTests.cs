using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Backend.Data;
using Backend.Forms;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Backend.Tests.Integration;

[Collection("Integration")]
public class SubmissionProcessingTests
{
    private readonly IntegrationTestFactory _factory;

    public SubmissionProcessingTests(IntegrationTestFactory factory)
    {
        _factory = factory;
    }

    private sealed class SubmitResponse
    {
        public bool Success { get; set; }
        public int SubmissionId { get; set; }
        public Guid? AworkProjectId { get; set; }
        public Guid? AworkTaskId { get; set; }
    }

    [Theory]
    [InlineData(false, "/api/v1/tasks")]
    [InlineData(true, "/api/v1/tasks?skipCreatorAsWatcher=true")]
    public async Task SubmitForm_OnlyAddsWatcherOptOutWhenEnabled(bool skipCreatorAsWatcher, string expectedTaskPath)
    {
        var (_, token) = await _factory.SeedUserAsync();
        using var authedClient = _factory.CreateAuthenticatedClient(token);
        var taskName = $"Watcher setting {Guid.NewGuid():N}";
        var fields = new[] { new { id = "task-name", type = "text", label = "Name" } };
        var mappings = new
        {
            taskFieldMappings = new[] { new { formFieldId = "task-name", aworkField = "name" } },
            projectFieldMappings = Array.Empty<object>()
        };

        var createResponse = await authedClient.PostAsJsonAsync("/api/forms", new CreateFormDto
        {
            Name = "Watcher form",
            FieldsJson = JsonSerializer.Serialize(fields),
            FieldMappingsJson = JsonSerializer.Serialize(mappings),
            ActionType = "task",
            AworkProjectId = IntegrationTestFactory.AworkProjectId,
            AworkTypeOfWorkId = IntegrationTestFactory.AworkTypeOfWorkId,
            SkipCreatorAsWatcher = skipCreatorAsWatcher
        });
        createResponse.EnsureSuccessStatusCode();
        var form = await createResponse.Content.ReadFromJsonAsync<FormDetailDto>();
        Assert.NotNull(form);
        Assert.Equal(skipCreatorAsWatcher, form.SkipCreatorAsWatcher);

        using var publicClient = _factory.CreateClient();
        var submitResponse = await publicClient.PostAsJsonAsync($"/api/f/{form.PublicId}/submit", new CreateSubmissionDto
        {
            Data = new Dictionary<string, object> { ["task-name"] = taskName }
        });
        Assert.Equal(HttpStatusCode.Created, submitResponse.StatusCode);

        var requests = await GetAworkRequestsAsync(expectedTaskPath);
        Assert.Single(requests, request => request.Body.Contains(taskName, StringComparison.Ordinal));
    }

    [Fact]
    public async Task SubmitForm_ActionBoth_CreatesProjectAndTask()
    {
        var (_, token) = await _factory.SeedUserAsync();
        using var authedClient = _factory.CreateAuthenticatedClient(token);

        var fields = new[]
        {
            new { id = "field-name", type = "text", label = "Name" },
            new { id = "field-desc", type = "text", label = "Description" },
            new { id = "field-tags", type = "text", label = "Tags" }
        };

        var mappings = new
        {
            taskFieldMappings = new[]
            {
                new { formFieldId = "field-name", aworkField = "name" },
                new { formFieldId = "field-desc", aworkField = "description" },
                new { formFieldId = "field-tags", aworkField = "tags" }
            },
            projectFieldMappings = new[]
            {
                new { formFieldId = "field-name", aworkField = "name" },
                new { formFieldId = "field-desc", aworkField = "description" }
            }
        };

        var createDto = new CreateFormDto
        {
            Name = "Both Form",
            FieldsJson = JsonSerializer.Serialize(fields),
            FieldMappingsJson = JsonSerializer.Serialize(mappings),
            ActionType = "both",
            AworkProjectTypeId = IntegrationTestFactory.AworkProjectTypeId,
            AworkTaskStatusId = IntegrationTestFactory.AworkTaskStatusId,
            AworkTaskListId = IntegrationTestFactory.AworkTaskListId,
            AworkTypeOfWorkId = IntegrationTestFactory.AworkTypeOfWorkId,
            AworkAssigneeIds = [IntegrationTestFactory.AworkUserId, IntegrationTestFactory.AworkSecondUserId],
            AworkTaskTag = "form-tag",
            IsActive = true
        };

        var createResponse = await authedClient.PostAsJsonAsync("/api/forms", createDto);
        createResponse.EnsureSuccessStatusCode();
        var created = await createResponse.Content.ReadFromJsonAsync<FormDetailDto>();
        Assert.NotNull(created);

        using var publicClient = _factory.CreateClient();
        var submitDto = new CreateSubmissionDto
        {
            Data = new Dictionary<string, object>
            {
                ["field-name"] = "Submission Name",
                ["field-desc"] = "Submission Description",
                ["field-tags"] = "alpha, beta"
            }
        };

        var submitResponse = await publicClient.PostAsJsonAsync($"/api/f/{created!.PublicId}/submit", submitDto);
        Assert.Equal(HttpStatusCode.Created, submitResponse.StatusCode);

        var raw = await submitResponse.Content.ReadAsStringAsync();
        var payload = JsonSerializer.Deserialize<SubmitResponse>(raw, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(payload);
        Assert.True(payload!.Success);
        Assert.True(payload.AworkProjectId.HasValue, raw);
        Assert.True(payload.AworkTaskId.HasValue, raw);
        Assert.Equal(IntegrationTestFactory.AworkCreatedProjectId, payload.AworkProjectId.Value);
        Assert.Equal(IntegrationTestFactory.AworkCreatedTaskId, payload.AworkTaskId.Value);

        // All configured assignees are sent in a single setassignees call.
        var assigneeBodies = await GetAworkRequestBodiesAsync($"/api/v1/tasks/{IntegrationTestFactory.AworkCreatedTaskId}/setassignees", "POST");
        var assigneeBody = Assert.Single(assigneeBodies);
        Assert.Contains(IntegrationTestFactory.AworkUserId.ToString(), assigneeBody);
        Assert.Contains(IntegrationTestFactory.AworkSecondUserId.ToString(), assigneeBody);
    }

    [Fact]
    public async Task SubmitForm_UsesCreatorAccessToken_EvenAfterAnotherUserUpdatesForm()
    {
        var workspaceId = Guid.NewGuid();
        var uniqueTaskName = $"Creator Token {Guid.NewGuid():N}";
        var (owner, ownerToken) = await _factory.SeedUserAsync(workspaceId, "owner-access-token", "owner-submit@test.local", "Owner");
        var (_, teammateToken) = await _factory.SeedUserAsync(workspaceId, "teammate-access-token", "teammate-submit@test.local", "Teammate");
        using var ownerClient = _factory.CreateAuthenticatedClient(ownerToken);
        using var teammateClient = _factory.CreateAuthenticatedClient(teammateToken);

        var fields = new[]
        {
            new { id = "field-name", type = "text", label = "Name", required = true }
        };

        var mappings = new
        {
            taskFieldMappings = new[]
            {
                new { formFieldId = "field-name", aworkField = "name" }
            },
            projectFieldMappings = Array.Empty<object>()
        };

        var createResponse = await ownerClient.PostAsJsonAsync("/api/forms", new CreateFormDto
        {
            Name = "Owner Token Form",
            FieldsJson = JsonSerializer.Serialize(fields),
            FieldMappingsJson = JsonSerializer.Serialize(mappings),
            ActionType = "task",
            AworkProjectId = IntegrationTestFactory.AworkProjectId,
            AworkTypeOfWorkId = IntegrationTestFactory.AworkTypeOfWorkId,
            IsSharedWithWorkspace = true,
            IsActive = true
        });
        createResponse.EnsureSuccessStatusCode();
        var created = await createResponse.Content.ReadFromJsonAsync<FormDetailDto>();
        Assert.NotNull(created);
        Assert.Equal(owner.Id, created!.CreatedBy);

        var updateResponse = await teammateClient.PutAsJsonAsync($"/api/forms/{created.Id}", new UpdateFormDto
        {
            Name = created.Name,
            Description = "Updated by teammate",
            NameTranslations = created.NameTranslations,
            DescriptionTranslations = created.DescriptionTranslations,
            FieldsJson = created.FieldsJson,
            ActionType = created.ActionType,
            AworkProjectId = created.AworkProjectId,
            AworkProjectTypeId = created.AworkProjectTypeId,
            AworkTaskListId = created.AworkTaskListId,
            AworkTaskStatusId = created.AworkTaskStatusId,
            AworkTypeOfWorkId = created.AworkTypeOfWorkId,
            AworkAssigneeIds = created.AworkAssigneeIds,
            AworkTaskIsPriority = created.AworkTaskIsPriority,
            AworkTaskTag = created.AworkTaskTag,
            FieldMappingsJson = created.FieldMappingsJson,
            PrimaryColor = created.PrimaryColor,
            BackgroundColor = created.BackgroundColor,
            LogoUrl = created.LogoUrl,
            IsSharedWithWorkspace = created.IsSharedWithWorkspace,
            IsActive = created.IsActive
        });
        updateResponse.EnsureSuccessStatusCode();
        var updated = await updateResponse.Content.ReadFromJsonAsync<FormDetailDto>();
        Assert.NotNull(updated);
        Assert.Equal(owner.Id, updated!.CreatedBy);
        Assert.NotEqual(owner.Id, updated.UpdatedBy);

        using var publicClient = _factory.CreateClient();
        var submitResponse = await publicClient.PostAsJsonAsync($"/api/f/{created.PublicId}/submit", new CreateSubmissionDto
        {
            Data = new Dictionary<string, object>
            {
                ["field-name"] = uniqueTaskName
            }
        });
        Assert.Equal(HttpStatusCode.Created, submitResponse.StatusCode);

        var requests = await GetAworkRequestsAsync("/api/v1/tasks", "POST");
        var matchingRequest = Assert.Single(requests, request => request.Body.Contains(uniqueTaskName, StringComparison.Ordinal));
        Assert.Equal("Bearer owner-access-token", matchingRequest.Authorization);
    }

    [Fact]
    public async Task SubmitForm_RefreshesExpiredCreatorTokenBeforeCreatingTask()
    {
        var workspaceId = Guid.NewGuid();
        var uniqueTaskName = $"Refreshed Token {Guid.NewGuid():N}";
        var (owner, ownerToken) = await _factory.SeedUserAsync(workspaceId, "stale-owner-access-token", "owner-refresh@test.local", "Owner Refresh");

        using (var scope = _factory.Services.CreateScope())
        {
            var dbFactory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>();
            await using var db = await dbFactory.CreateDbContextAsync();
            var dbUser = await db.Users.SingleAsync(user => user.Id == owner.Id);
            dbUser.RefreshToken = "owner-refresh-token";
            dbUser.TokenExpiresAt = DateTime.UtcNow.AddMinutes(-10);
            await db.SaveChangesAsync();
        }

        using var ownerClient = _factory.CreateAuthenticatedClient(ownerToken);

        var fields = new[]
        {
            new { id = "field-name", type = "text", label = "Name", required = true }
        };

        var mappings = new
        {
            taskFieldMappings = new[]
            {
                new { formFieldId = "field-name", aworkField = "name" }
            },
            projectFieldMappings = Array.Empty<object>()
        };

        var createResponse = await ownerClient.PostAsJsonAsync("/api/forms", new CreateFormDto
        {
            Name = "Refresh Token Form",
            FieldsJson = JsonSerializer.Serialize(fields),
            FieldMappingsJson = JsonSerializer.Serialize(mappings),
            ActionType = "task",
            AworkProjectId = IntegrationTestFactory.AworkProjectId,
            AworkTypeOfWorkId = IntegrationTestFactory.AworkTypeOfWorkId,
            IsActive = true
        });
        createResponse.EnsureSuccessStatusCode();
        var created = await createResponse.Content.ReadFromJsonAsync<FormDetailDto>();
        Assert.NotNull(created);

        using var publicClient = _factory.CreateClient();
        var submitResponse = await publicClient.PostAsJsonAsync($"/api/f/{created!.PublicId}/submit", new CreateSubmissionDto
        {
            Data = new Dictionary<string, object>
            {
                ["field-name"] = uniqueTaskName
            }
        });
        Assert.Equal(HttpStatusCode.Created, submitResponse.StatusCode);

        var requests = await GetAworkRequestsAsync("/api/v1/tasks", "POST");
        var matchingRequest = Assert.Single(requests, request => request.Body.Contains(uniqueTaskName, StringComparison.Ordinal));
        Assert.Equal("Bearer refreshed-access-token", matchingRequest.Authorization);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDbFactory = verifyScope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>();
        await using var verifyDb = await verifyDbFactory.CreateDbContextAsync();
        var refreshedUser = await verifyDb.Users.SingleAsync(user => user.Id == owner.Id);
        Assert.Equal("refreshed-access-token", refreshedUser.AccessToken);
        Assert.Equal("rotated-refresh-token", refreshedUser.RefreshToken);
        Assert.True(refreshedUser.TokenExpiresAt > DateTime.UtcNow);
    }

    [Fact]
    public async Task SubmitForm_SelectMapping_UsesPrimaryOptionLabelForTags()
    {
        var (_, token) = await _factory.SeedUserAsync();
        using var authedClient = _factory.CreateAuthenticatedClient(token);

        var fields = new[]
        {
            new
            {
                id = "field-tags",
                type = "select",
                label = "Kategorie",
                options = new[]
                {
                    new { label = "Produkt", value = "option1" },
                    new { label = "Support", value = "option2" }
                }
            }
        };

        var mappings = new
        {
            taskFieldMappings = new[]
            {
                new { formFieldId = "field-tags", aworkField = "tags" }
            },
            projectFieldMappings = Array.Empty<object>()
        };

        var createDto = new CreateFormDto
        {
            Name = "Tag Mapping Form",
            FieldsJson = JsonSerializer.Serialize(fields),
            FieldMappingsJson = JsonSerializer.Serialize(mappings),
            ActionType = "task",
            AworkProjectId = IntegrationTestFactory.AworkProjectId,
            AworkTypeOfWorkId = IntegrationTestFactory.AworkTypeOfWorkId,
            IsActive = true
        };

        var createResponse = await authedClient.PostAsJsonAsync("/api/forms", createDto);
        createResponse.EnsureSuccessStatusCode();
        var created = await createResponse.Content.ReadFromJsonAsync<FormDetailDto>();
        Assert.NotNull(created);

        using var publicClient = _factory.CreateClient();
        var submitDto = new CreateSubmissionDto
        {
            Data = new Dictionary<string, object>
            {
                ["field-tags"] = "option2"
            }
        };

        var submitResponse = await publicClient.PostAsJsonAsync($"/api/f/{created!.PublicId}/submit", submitDto);
        Assert.Equal(HttpStatusCode.Created, submitResponse.StatusCode);

        var addTagsBodies = await GetAworkRequestBodiesAsync("/api/v1/tasks/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/addtags");
        Assert.Contains(addTagsBodies, body => body.Contains("\"name\":\"Support\""));
        Assert.DoesNotContain(addTagsBodies, body => body.Contains("\"name\":\"option2\""));
    }

    [Fact]
    public async Task SubmitForm_ChecklistMapping_CreatesOneChecklistItemPerSelectedOption()
    {
        var (_, token) = await _factory.SeedUserAsync();
        using var authedClient = _factory.CreateAuthenticatedClient(token);

        var fields = new object[]
        {
            new
            {
                id = "field-services",
                type = "multiselect",
                label = "Gewünschte Leistungen",
                options = new[]
                {
                    new { label = "Option 1", value = "opt1" },
                    new { label = "Option 2", value = "opt2" },
                    new { label = "Option 3", value = "opt3" }
                }
            },
            new { id = "field-note", type = "text", label = "Notiz" }
        };

        var mappings = new
        {
            taskFieldMappings = new[]
            {
                new { formFieldId = "field-services", aworkField = "checklist" },
                new { formFieldId = "field-note", aworkField = "checklist" }
            },
            projectFieldMappings = Array.Empty<object>()
        };

        var createDto = new CreateFormDto
        {
            Name = "Checklist Mapping Form",
            FieldsJson = JsonSerializer.Serialize(fields),
            FieldMappingsJson = JsonSerializer.Serialize(mappings),
            ActionType = "task",
            AworkProjectId = IntegrationTestFactory.AworkProjectId,
            AworkTypeOfWorkId = IntegrationTestFactory.AworkTypeOfWorkId,
            IsActive = true
        };

        var createResponse = await authedClient.PostAsJsonAsync("/api/forms", createDto);
        createResponse.EnsureSuccessStatusCode();
        var created = await createResponse.Content.ReadFromJsonAsync<FormDetailDto>();
        Assert.NotNull(created);

        using var publicClient = _factory.CreateClient();
        var submitDto = new CreateSubmissionDto
        {
            Data = new Dictionary<string, object>
            {
                ["field-services"] = new[] { "opt1", "opt2" },
                ["field-note"] = "Bitte Rückruf"
            }
        };

        var submitResponse = await publicClient.PostAsJsonAsync($"/api/f/{created!.PublicId}/submit", submitDto);
        Assert.Equal(HttpStatusCode.Created, submitResponse.StatusCode);

        var checklistBodies = await GetAworkRequestBodiesAsync("/api/v1/tasks/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/checklistitems");
        Assert.Equal(3, checklistBodies.Count);
        var names = checklistBodies.Select(body => GetJsonStringProperty(body, "name")).ToList();
        Assert.Contains("Gewünschte Leistungen: Option 1", names);
        Assert.Contains("Gewünschte Leistungen: Option 2", names);
        Assert.DoesNotContain(names, name => name?.Contains("Option 3") == true);
        Assert.Contains("Notiz: Bitte Rückruf", names);
    }

    [Fact]
    public async Task SubmitForm_MultipleDescriptionMappings_AppendsStructuredSections()
    {
        var (_, token) = await _factory.SeedUserAsync();
        using var authedClient = _factory.CreateAuthenticatedClient(token);

        var fields = new[]
        {
            new { id = "field-name", type = "text", label = "Name" },
            new { id = "field-goals", type = "textarea", label = "Ziele" },
            new { id = "field-audience", type = "textarea", label = "Zielgruppe" },
            new { id = "field-usp", type = "textarea", label = "USP" }
        };

        var mappings = new
        {
            taskFieldMappings = new[]
            {
                new { formFieldId = "field-name", aworkField = "name" },
                new { formFieldId = "field-goals", aworkField = "description" },
                new { formFieldId = "field-audience", aworkField = "description" },
                new { formFieldId = "field-usp", aworkField = "description" }
            },
            projectFieldMappings = Array.Empty<object>()
        };

        var createDto = new CreateFormDto
        {
            Name = "Structured Description Form",
            FieldsJson = JsonSerializer.Serialize(fields),
            FieldMappingsJson = JsonSerializer.Serialize(mappings),
            ActionType = "task",
            AworkProjectId = IntegrationTestFactory.AworkProjectId,
            AworkTypeOfWorkId = IntegrationTestFactory.AworkTypeOfWorkId,
            IsActive = true
        };

        var createResponse = await authedClient.PostAsJsonAsync("/api/forms", createDto);
        createResponse.EnsureSuccessStatusCode();
        var created = await createResponse.Content.ReadFromJsonAsync<FormDetailDto>();
        Assert.NotNull(created);

        using var publicClient = _factory.CreateClient();
        var submitDto = new CreateSubmissionDto
        {
            Data = new Dictionary<string, object>
            {
                ["field-name"] = "Projekt-Briefing",
                ["field-goals"] = "Mehr Leads generieren",
                ["field-audience"] = "B2B Marketing Teams",
                ["field-usp"] = "Schnellere Umsetzung"
            }
        };

        var submitResponse = await publicClient.PostAsJsonAsync($"/api/f/{created!.PublicId}/submit", submitDto);
        Assert.Equal(HttpStatusCode.Created, submitResponse.StatusCode);

        var taskBodies = await GetAworkRequestBodiesAsync("/api/v1/tasks", "POST");
        var taskBody = Assert.Single(taskBodies, body => body.Contains("\"name\":\"Projekt-Briefing\""));
        var description = GetJsonStringProperty(taskBody, "description");

        Assert.Equal(
            "<p><strong>Ziele</strong></p><p>Mehr Leads generieren</p><p><strong>Zielgruppe</strong></p><p>B2B Marketing Teams</p><p><strong>USP</strong></p><p>Schnellere Umsetzung</p>",
            description);
    }

    [Fact]
    public async Task SubmitForm_RatingMapping_AppendsScaleToDescriptionButKeepsRawNumberForNumberCustomField()
    {
        var (_, token) = await _factory.SeedUserAsync();
        using var authedClient = _factory.CreateAuthenticatedClient(token);

        var fields = new object[]
        {
            new { id = "field-name", type = "text", label = "Name" },
            new { id = "field-rating", type = "rating", label = "Zufriedenheit", ratingMax = 5, ratingStyle = "stars" }
        };

        var mappings = new
        {
            taskFieldMappings = new[]
            {
                new { formFieldId = "field-name", aworkField = "name" },
                new { formFieldId = "field-rating", aworkField = "description" },
                new { formFieldId = "field-rating", aworkField = $"custom:{IntegrationTestFactory.AworkNumberCustomFieldId}" }
            },
            projectFieldMappings = Array.Empty<object>()
        };

        var createDto = new CreateFormDto
        {
            Name = "Rating Form",
            FieldsJson = JsonSerializer.Serialize(fields),
            FieldMappingsJson = JsonSerializer.Serialize(mappings),
            ActionType = "task",
            AworkProjectId = IntegrationTestFactory.AworkProjectId,
            AworkTypeOfWorkId = IntegrationTestFactory.AworkTypeOfWorkId,
            IsActive = true
        };

        var createResponse = await authedClient.PostAsJsonAsync("/api/forms", createDto);
        createResponse.EnsureSuccessStatusCode();
        var created = await createResponse.Content.ReadFromJsonAsync<FormDetailDto>();
        Assert.NotNull(created);

        using var publicClient = _factory.CreateClient();
        var submitDto = new CreateSubmissionDto
        {
            Data = new Dictionary<string, object>
            {
                ["field-name"] = "Feedback",
                ["field-rating"] = 4
            }
        };

        var submitResponse = await publicClient.PostAsJsonAsync($"/api/f/{created!.PublicId}/submit", submitDto);
        Assert.Equal(HttpStatusCode.Created, submitResponse.StatusCode);

        var taskBodies = await GetAworkRequestBodiesAsync("/api/v1/tasks", "POST");
        var taskBody = Assert.Single(taskBodies, body => body.Contains("\"name\":\"Feedback\""));
        var description = GetJsonStringProperty(taskBody, "description");

        Assert.Equal("4/5", description);

        var customFieldBodies = await GetAworkRequestBodiesAsync($"/api/v1/tasks/{IntegrationTestFactory.AworkCreatedTaskId}/setcustomfields", "POST");
        Assert.Contains(customFieldBodies, body =>
            body.Contains($"\"customFieldDefinitionId\":\"{IntegrationTestFactory.AworkNumberCustomFieldId}\"") &&
            body.Contains("\"numberValue\":4"));
    }

    [Theory]
    [InlineData("999")]
    [InlineData("4.5")]
    [InlineData("\"oops\"")]
    [InlineData("0")]
    public async Task SubmitForm_RatingOutsideConfiguredScale_ReturnsBadRequest(string ratingJson)
    {
        var (_, token) = await _factory.SeedUserAsync();
        using var authedClient = _factory.CreateAuthenticatedClient(token);

        var fields = new object[]
        {
            new { id = "field-rating", type = "rating", label = "Zufriedenheit", ratingMax = 5, ratingStyle = "stars" }
        };

        var createDto = new CreateFormDto
        {
            Name = "Rating Validation Form",
            FieldsJson = JsonSerializer.Serialize(fields),
            FieldMappingsJson = JsonSerializer.Serialize(new { taskFieldMappings = Array.Empty<object>(), projectFieldMappings = Array.Empty<object>() }),
            ActionType = "task",
            AworkProjectId = IntegrationTestFactory.AworkProjectId,
            AworkTypeOfWorkId = IntegrationTestFactory.AworkTypeOfWorkId,
            IsActive = true
        };

        var createResponse = await authedClient.PostAsJsonAsync("/api/forms", createDto);
        createResponse.EnsureSuccessStatusCode();
        var created = await createResponse.Content.ReadFromJsonAsync<FormDetailDto>();
        Assert.NotNull(created);

        using var publicClient = _factory.CreateClient();
        var payload = new StringContent($"{{\"data\":{{\"field-rating\":{ratingJson}}}}}", System.Text.Encoding.UTF8, "application/json");
        var submitResponse = await publicClient.PostAsync($"/api/f/{created!.PublicId}/submit", payload);

        Assert.Equal(HttpStatusCode.BadRequest, submitResponse.StatusCode);
        var body = await submitResponse.Content.ReadAsStringAsync();
        Assert.Contains("between 1 and 5", body);
    }

    [Fact]
    public async Task SubmitForm_MoreThanTwentyFiles_ReturnsBadRequest()
    {
        var (_, token) = await _factory.SeedUserAsync();
        using var authedClient = _factory.CreateAuthenticatedClient(token);

        var fields = new object[]
        {
            new { id = "field-files", type = "file", label = "Attachments" }
        };
        var createDto = new CreateFormDto
        {
            Name = "File Count Validation Form",
            FieldsJson = JsonSerializer.Serialize(fields),
            FieldMappingsJson = JsonSerializer.Serialize(new { taskFieldMappings = Array.Empty<object>(), projectFieldMappings = Array.Empty<object>() }),
            ActionType = "task",
            AworkProjectId = IntegrationTestFactory.AworkProjectId,
            AworkTypeOfWorkId = IntegrationTestFactory.AworkTypeOfWorkId,
            IsActive = true
        };

        var createResponse = await authedClient.PostAsJsonAsync("/api/forms", createDto);
        createResponse.EnsureSuccessStatusCode();
        var created = await createResponse.Content.ReadFromJsonAsync<FormDetailDto>();
        Assert.NotNull(created);

        var files = Enumerable.Range(1, 21)
            .Select(index => new { fileName = $"file-{index}.pdf", fileUrl = $"/api/files/{Guid.NewGuid()}", fileSize = 10 })
            .ToArray();
        using var publicClient = _factory.CreateClient();
        var submitResponse = await publicClient.PostAsJsonAsync($"/api/f/{created!.PublicId}/submit", new CreateSubmissionDto
        {
            Data = new Dictionary<string, object> { ["field-files"] = files }
        });

        Assert.Equal(HttpStatusCode.BadRequest, submitResponse.StatusCode);
        Assert.Contains("at most 20 files", await submitResponse.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task SubmitForm_ZeroBasedNumericRating_AcceptsZero()
    {
        var (_, token) = await _factory.SeedUserAsync();
        using var authedClient = _factory.CreateAuthenticatedClient(token);

        var fields = new object[]
        {
            new { id = "field-name", type = "text", label = "Name" },
            new { id = "field-nps", type = "rating", label = "NPS", ratingMin = 0, ratingMax = 10, ratingStyle = "numbers" }
        };

        var mappings = new
        {
            taskFieldMappings = new[]
            {
                new { formFieldId = "field-name", aworkField = "name" },
                new { formFieldId = "field-nps", aworkField = "description" }
            },
            projectFieldMappings = Array.Empty<object>()
        };

        var createDto = new CreateFormDto
        {
            Name = "NPS Form",
            FieldsJson = JsonSerializer.Serialize(fields),
            FieldMappingsJson = JsonSerializer.Serialize(mappings),
            ActionType = "task",
            AworkProjectId = IntegrationTestFactory.AworkProjectId,
            AworkTypeOfWorkId = IntegrationTestFactory.AworkTypeOfWorkId,
            IsActive = true
        };

        var createResponse = await authedClient.PostAsJsonAsync("/api/forms", createDto);
        createResponse.EnsureSuccessStatusCode();
        var created = await createResponse.Content.ReadFromJsonAsync<FormDetailDto>();
        Assert.NotNull(created);

        using var publicClient = _factory.CreateClient();
        var submitDto = new CreateSubmissionDto
        {
            Data = new Dictionary<string, object>
            {
                ["field-name"] = "NPS Antwort",
                ["field-nps"] = 0
            }
        };

        var submitResponse = await publicClient.PostAsJsonAsync($"/api/f/{created!.PublicId}/submit", submitDto);
        Assert.Equal(HttpStatusCode.Created, submitResponse.StatusCode);

        var taskBodies = await GetAworkRequestBodiesAsync("/api/v1/tasks", "POST");
        var taskBody = Assert.Single(taskBodies, body => body.Contains("\"name\":\"NPS Antwort\""));
        Assert.Equal("0/10", GetJsonStringProperty(taskBody, "description"));
    }

    [Fact]
    public async Task SubmitForm_MultipleProjectDescriptionMappings_AppendsStructuredSections()
    {
        var (_, token) = await _factory.SeedUserAsync();
        using var authedClient = _factory.CreateAuthenticatedClient(token);

        var fields = new[]
        {
            new { id = "field-name", type = "text", label = "Name" },
            new { id = "field-goals", type = "textarea", label = "Ziele" },
            new { id = "field-audience", type = "textarea", label = "Zielgruppe" },
            new { id = "field-usp", type = "textarea", label = "USP" }
        };

        var mappings = new
        {
            taskFieldMappings = Array.Empty<object>(),
            projectFieldMappings = new[]
            {
                new { formFieldId = "field-name", aworkField = "name" },
                new { formFieldId = "field-goals", aworkField = "description" },
                new { formFieldId = "field-audience", aworkField = "description" },
                new { formFieldId = "field-usp", aworkField = "description" }
            }
        };

        var createDto = new CreateFormDto
        {
            Name = "Structured Project Description Form",
            FieldsJson = JsonSerializer.Serialize(fields),
            FieldMappingsJson = JsonSerializer.Serialize(mappings),
            ActionType = "project",
            AworkProjectTypeId = IntegrationTestFactory.AworkProjectTypeId,
            IsActive = true
        };

        var createResponse = await authedClient.PostAsJsonAsync("/api/forms", createDto);
        createResponse.EnsureSuccessStatusCode();
        var created = await createResponse.Content.ReadFromJsonAsync<FormDetailDto>();
        Assert.NotNull(created);

        using var publicClient = _factory.CreateClient();
        var submitDto = new CreateSubmissionDto
        {
            Data = new Dictionary<string, object>
            {
                ["field-name"] = "Projekt-Briefing",
                ["field-goals"] = "Mehr Leads generieren",
                ["field-audience"] = "B2B Marketing Teams",
                ["field-usp"] = "Schnellere Umsetzung"
            }
        };

        var submitResponse = await publicClient.PostAsJsonAsync($"/api/f/{created!.PublicId}/submit", submitDto);
        Assert.Equal(HttpStatusCode.Created, submitResponse.StatusCode);

        var projectBodies = await GetAworkRequestBodiesAsync("/api/v1/projects", "POST");
        var projectBody = Assert.Single(projectBodies, body => body.Contains("\"name\":\"Projekt-Briefing\""));
        var description = GetJsonStringProperty(projectBody, "description");

        Assert.Equal(
            "<p><strong>Ziele</strong></p><p>Mehr Leads generieren</p><p><strong>Zielgruppe</strong></p><p>B2B Marketing Teams</p><p><strong>USP</strong></p><p>Schnellere Umsetzung</p>",
            description);
    }

    [Fact]
    public async Task SubmitForm_TypeOfWorkMapping_CreatesWhenMissing_UsingPrimaryLabel()
    {
        var (_, token) = await _factory.SeedUserAsync();
        using var authedClient = _factory.CreateAuthenticatedClient(token);

        var fields = new[]
        {
            new
            {
                id = "field-type",
                type = "select",
                label = "Tätigkeit",
                required = true,
                options = new[]
                {
                    new { label = "Bugfix", value = "option1" },
                    new { label = "Entwicklung", value = "option2" }
                }
            }
        };

        var mappings = new
        {
            taskFieldMappings = new[]
            {
                new { formFieldId = "field-type", aworkField = "typeOfWork" }
            },
            projectFieldMappings = Array.Empty<object>()
        };

        var createDto = new CreateFormDto
        {
            Name = "TypeOfWork Mapping Form",
            FieldsJson = JsonSerializer.Serialize(fields),
            FieldMappingsJson = JsonSerializer.Serialize(mappings),
            ActionType = "task",
            AworkProjectId = IntegrationTestFactory.AworkProjectId,
            IsActive = true
        };

        var createResponse = await authedClient.PostAsJsonAsync("/api/forms", createDto);
        createResponse.EnsureSuccessStatusCode();
        var created = await createResponse.Content.ReadFromJsonAsync<FormDetailDto>();
        Assert.NotNull(created);

        using var publicClient = _factory.CreateClient();
        var submitDto = new CreateSubmissionDto
        {
            Data = new Dictionary<string, object>
            {
                ["field-type"] = "option2"
            }
        };

        var submitResponse = await publicClient.PostAsJsonAsync($"/api/f/{created!.PublicId}/submit", submitDto);
        Assert.Equal(HttpStatusCode.Created, submitResponse.StatusCode);

        var createTypeBodies = await GetAworkRequestBodiesAsync("/api/v1/typeofwork", "POST");
        Assert.Contains(createTypeBodies, body => body.Contains("\"name\":\"Entwicklung\""));

        var taskBodies = await GetAworkRequestBodiesAsync("/api/v1/tasks", "POST");
        Assert.Contains(taskBodies, body => body.Contains($"\"typeOfWorkId\":\"{IntegrationTestFactory.AworkCreatedTypeOfWorkId}\""));
    }

    [Fact]
    public async Task SubmitForm_CustomSelectMapping_UsesOptionLabelForSelectionResolution()
    {
        var (_, token) = await _factory.SeedUserAsync();
        using var authedClient = _factory.CreateAuthenticatedClient(token);

        var fields = new[]
        {
            new
            {
                id = "field-category",
                type = "select",
                label = "Kategorie",
                options = new[]
                {
                    new { label = "Customer Success", value = "customer-success" }
                }
            }
        };

        var mappings = new
        {
            taskFieldMappings = new[]
            {
                new { formFieldId = "field-category", aworkField = $"custom:{IntegrationTestFactory.AworkSelectCustomFieldId}" }
            },
            projectFieldMappings = Array.Empty<object>()
        };

        var createDto = new CreateFormDto
        {
            Name = "Custom Select Mapping Form",
            FieldsJson = JsonSerializer.Serialize(fields),
            FieldMappingsJson = JsonSerializer.Serialize(mappings),
            ActionType = "task",
            AworkProjectId = IntegrationTestFactory.AworkProjectId,
            AworkTypeOfWorkId = IntegrationTestFactory.AworkTypeOfWorkId,
            IsActive = true
        };

        var createResponse = await authedClient.PostAsJsonAsync("/api/forms", createDto);
        createResponse.EnsureSuccessStatusCode();
        var created = await createResponse.Content.ReadFromJsonAsync<FormDetailDto>();
        Assert.NotNull(created);

        using var publicClient = _factory.CreateClient();
        var submitDto = new CreateSubmissionDto
        {
            Data = new Dictionary<string, object>
            {
                ["field-category"] = "customer-success"
            }
        };

        var submitResponse = await publicClient.PostAsJsonAsync($"/api/f/{created!.PublicId}/submit", submitDto);
        Assert.Equal(HttpStatusCode.Created, submitResponse.StatusCode);

        var customFieldBodies = await GetAworkRequestBodiesAsync($"/api/v1/tasks/{IntegrationTestFactory.AworkCreatedTaskId}/setcustomfields", "POST");
        Assert.Contains(customFieldBodies, body =>
            body.Contains($"\"customFieldDefinitionId\":\"{IntegrationTestFactory.AworkSelectCustomFieldId}\"") &&
            body.Contains($"\"selectionOptionIdValue\":\"{IntegrationTestFactory.AworkSelectOptionId}\""));
    }

    [Fact]
    public async Task SubmitForm_SelectMappedToCustomTextField_UsesPrimaryOptionLabel()
    {
        var (_, token) = await _factory.SeedUserAsync();
        using var authedClient = _factory.CreateAuthenticatedClient(token);

        var fields = new[]
        {
            new
            {
                id = "field-category",
                type = "select",
                label = "Kategorie",
                options = new[]
                {
                    new { label = "SAK", value = "option1" },
                    new { label = "CUT", value = "option2" }
                }
            }
        };

        var mappings = new
        {
            taskFieldMappings = new[]
            {
                new { formFieldId = "field-category", aworkField = $"custom:{IntegrationTestFactory.AworkCustomFieldId}" }
            },
            projectFieldMappings = Array.Empty<object>()
        };

        var createDto = new CreateFormDto
        {
            Name = "Custom Text Mapping Form",
            FieldsJson = JsonSerializer.Serialize(fields),
            FieldMappingsJson = JsonSerializer.Serialize(mappings),
            ActionType = "task",
            AworkProjectId = IntegrationTestFactory.AworkProjectId,
            AworkTypeOfWorkId = IntegrationTestFactory.AworkTypeOfWorkId,
            IsActive = true
        };

        var createResponse = await authedClient.PostAsJsonAsync("/api/forms", createDto);
        createResponse.EnsureSuccessStatusCode();
        var created = await createResponse.Content.ReadFromJsonAsync<FormDetailDto>();
        Assert.NotNull(created);

        using var publicClient = _factory.CreateClient();
        var submitDto = new CreateSubmissionDto
        {
            Data = new Dictionary<string, object>
            {
                ["field-category"] = "option1"
            }
        };

        var submitResponse = await publicClient.PostAsJsonAsync($"/api/f/{created!.PublicId}/submit", submitDto);
        Assert.Equal(HttpStatusCode.Created, submitResponse.StatusCode);

        var customFieldBodies = await GetAworkRequestBodiesAsync($"/api/v1/tasks/{IntegrationTestFactory.AworkCreatedTaskId}/setcustomfields", "POST");
        Assert.Contains(customFieldBodies, body =>
            body.Contains($"\"customFieldDefinitionId\":\"{IntegrationTestFactory.AworkCustomFieldId}\"") &&
            body.Contains("\"textValue\":\"SAK\"") &&
            !body.Contains("\"textValue\":\"option1\""));
    }

    [Fact]
    public async Task SubmitForm_CustomMultiSelectMapping_SendsSelectionOptionIdsValue()
    {
        var (_, token) = await _factory.SeedUserAsync();
        using var authedClient = _factory.CreateAuthenticatedClient(token);

        var fields = new[]
        {
            new
            {
                id = "field-areas",
                type = "multiselect",
                label = "Bereiche",
                options = new[]
                {
                    new { label = "Design, UX", value = "design-ux" },
                    new { label = "Engineering", value = "engineering" },
                    new { label = "Unknown", value = "unknown" }
                }
            }
        };

        var mappings = new
        {
            taskFieldMappings = new[]
            {
                new { formFieldId = "field-areas", aworkField = $"custom:{IntegrationTestFactory.AworkMultiSelectCustomFieldId}" }
            },
            projectFieldMappings = Array.Empty<object>()
        };

        var createDto = new CreateFormDto
        {
            Name = "Custom MultiSelect Mapping Form",
            FieldsJson = JsonSerializer.Serialize(fields),
            FieldMappingsJson = JsonSerializer.Serialize(mappings),
            ActionType = "task",
            AworkProjectId = IntegrationTestFactory.AworkProjectId,
            AworkTypeOfWorkId = IntegrationTestFactory.AworkTypeOfWorkId,
            IsActive = true
        };

        var createResponse = await authedClient.PostAsJsonAsync("/api/forms", createDto);
        createResponse.EnsureSuccessStatusCode();
        var created = await createResponse.Content.ReadFromJsonAsync<FormDetailDto>();
        Assert.NotNull(created);

        using var publicClient = _factory.CreateClient();
        var submitDto = new CreateSubmissionDto
        {
            Data = new Dictionary<string, object>
            {
                ["field-areas"] = new[] { "design-ux", "engineering", "unknown" }
            }
        };

        var submitResponse = await publicClient.PostAsJsonAsync($"/api/f/{created!.PublicId}/submit", submitDto);
        Assert.Equal(HttpStatusCode.Created, submitResponse.StatusCode);

        var customFieldBodies = await GetAworkRequestBodiesAsync($"/api/v1/tasks/{IntegrationTestFactory.AworkCreatedTaskId}/setcustomfields", "POST");
        Assert.Contains(customFieldBodies, body =>
            body.Contains($"\"customFieldDefinitionId\":\"{IntegrationTestFactory.AworkMultiSelectCustomFieldId}\"") &&
            body.Contains($"\"selectionOptionIdsValue\":[\"{IntegrationTestFactory.AworkMultiSelectOptionDesignId}\",\"{IntegrationTestFactory.AworkMultiSelectOptionEngineeringId}\"]") &&
            !body.Contains("\"selectionOptionIdValue\"") &&
            !body.Contains("\"textValue\""));
    }

    [Fact]
    public async Task SubmitForm_CustomColoredMultiSelectMapping_ResolvesCommaSeparatedTextAndDeduplicates()
    {
        var (_, token) = await _factory.SeedUserAsync();
        using var authedClient = _factory.CreateAuthenticatedClient(token);

        var fields = new object[]
        {
            new
            {
                id = "field-labels",
                type = "text",
                label = "Labels"
            }
        };

        var mappings = new
        {
            taskFieldMappings = new[]
            {
                new { formFieldId = "field-labels", aworkField = $"custom:{IntegrationTestFactory.AworkColoredMultiSelectCustomFieldId}" }
            },
            projectFieldMappings = Array.Empty<object>()
        };

        var createDto = new CreateFormDto
        {
            Name = "Colored MultiSelect Mapping Form",
            FieldsJson = JsonSerializer.Serialize(fields),
            FieldMappingsJson = JsonSerializer.Serialize(mappings),
            ActionType = "task",
            AworkProjectId = IntegrationTestFactory.AworkProjectId,
            AworkTypeOfWorkId = IntegrationTestFactory.AworkTypeOfWorkId,
            IsActive = true
        };

        var createResponse = await authedClient.PostAsJsonAsync("/api/forms", createDto);
        createResponse.EnsureSuccessStatusCode();
        var created = await createResponse.Content.ReadFromJsonAsync<FormDetailDto>();
        Assert.NotNull(created);

        using var publicClient = _factory.CreateClient();
        var submitDto = new CreateSubmissionDto
        {
            Data = new Dictionary<string, object>
            {
                ["field-labels"] = "red, Blue, RED"
            }
        };

        var submitResponse = await publicClient.PostAsJsonAsync($"/api/f/{created!.PublicId}/submit", submitDto);
        Assert.Equal(HttpStatusCode.Created, submitResponse.StatusCode);

        var customFieldBodies = await GetAworkRequestBodiesAsync($"/api/v1/tasks/{IntegrationTestFactory.AworkCreatedTaskId}/setcustomfields", "POST");
        Assert.Contains(customFieldBodies, body =>
            body.Contains($"\"customFieldDefinitionId\":\"{IntegrationTestFactory.AworkColoredMultiSelectCustomFieldId}\"") &&
            body.Contains($"\"selectionOptionIdsValue\":[\"{IntegrationTestFactory.AworkColoredMultiSelectOptionRedId}\",\"{IntegrationTestFactory.AworkColoredMultiSelectOptionBlueId}\"]") &&
            !body.Contains("\"selectionOptionIdValue\""));
    }

    [Fact]
    public async Task SubmitForm_MultipleFieldsMappedToSameCustomMultiSelect_MergesSelectionOptionIds()
    {
        var (_, token) = await _factory.SeedUserAsync();
        using var authedClient = _factory.CreateAuthenticatedClient(token);

        var fields = new[]
        {
            new
            {
                id = "field-primary-area",
                type = "select",
                label = "Primary Area",
                options = new[]
                {
                    new { label = "Engineering", value = "engineering" }
                }
            },
            new
            {
                id = "field-extra-areas",
                type = "multiselect",
                label = "Extra Areas",
                options = new[]
                {
                    new { label = "Engineering", value = "engineering" },
                    new { label = "QA", value = "qa" }
                }
            }
        };

        var mappings = new
        {
            taskFieldMappings = new[]
            {
                new { formFieldId = "field-primary-area", aworkField = $"custom:{IntegrationTestFactory.AworkMultiSelectCustomFieldId}" },
                new { formFieldId = "field-extra-areas", aworkField = $"custom:{IntegrationTestFactory.AworkMultiSelectCustomFieldId}" }
            },
            projectFieldMappings = Array.Empty<object>()
        };

        var createDto = new CreateFormDto
        {
            Name = "Merged MultiSelect Mapping Form",
            FieldsJson = JsonSerializer.Serialize(fields),
            FieldMappingsJson = JsonSerializer.Serialize(mappings),
            ActionType = "task",
            AworkProjectId = IntegrationTestFactory.AworkProjectId,
            AworkTypeOfWorkId = IntegrationTestFactory.AworkTypeOfWorkId,
            IsActive = true
        };

        var createResponse = await authedClient.PostAsJsonAsync("/api/forms", createDto);
        createResponse.EnsureSuccessStatusCode();
        var created = await createResponse.Content.ReadFromJsonAsync<FormDetailDto>();
        Assert.NotNull(created);

        using var publicClient = _factory.CreateClient();
        var submitDto = new CreateSubmissionDto
        {
            Data = new Dictionary<string, object>
            {
                ["field-primary-area"] = "engineering",
                ["field-extra-areas"] = new[] { "engineering", "qa" }
            }
        };

        var submitResponse = await publicClient.PostAsJsonAsync($"/api/f/{created!.PublicId}/submit", submitDto);
        Assert.Equal(HttpStatusCode.Created, submitResponse.StatusCode);

        var customFieldBodies = await GetAworkRequestBodiesAsync($"/api/v1/tasks/{IntegrationTestFactory.AworkCreatedTaskId}/setcustomfields", "POST");
        Assert.Contains(customFieldBodies, body =>
        {
            using var document = JsonDocument.Parse(body);
            var entries = document.RootElement.EnumerateArray()
                .Where(item => item.GetProperty("customFieldDefinitionId").GetGuid() == IntegrationTestFactory.AworkMultiSelectCustomFieldId)
                .ToList();
            if (entries.Count != 1)
                return false;

            var optionIds = entries[0].GetProperty("selectionOptionIdsValue")
                .EnumerateArray()
                .Select(item => item.GetGuid())
                .ToList();

            return optionIds.SequenceEqual(
                [IntegrationTestFactory.AworkMultiSelectOptionEngineeringId, IntegrationTestFactory.AworkMultiSelectOptionQaId]);
        });
    }

    [Fact]
    public async Task SubmitForm_CustomMultiSelect_ResolvesSlugifiedCommaLabelAndSkipsStaleGuidOnEmptyOptions()
    {
        var (_, token) = await _factory.SeedUserAsync();
        using var authedClient = _factory.CreateAuthenticatedClient(token);

        var fields = new object[]
        {
            new
            {
                id = "field-labels",
                type = "select",
                label = "Labels",
                options = new[]
                {
                    new { label = "Blue", value = "blue" },
                    new { label = "Other, Blue", value = "red" }
                }
            },
            new
            {
                id = "field-stale",
                type = "text",
                label = "Stale Option"
            }
        };

        var mappings = new
        {
            taskFieldMappings = new[]
            {
                new { formFieldId = "field-labels", aworkField = $"custom:{IntegrationTestFactory.AworkColoredMultiSelectCustomFieldId}" },
                new { formFieldId = "field-stale", aworkField = $"custom:{IntegrationTestFactory.AworkEmptyMultiSelectCustomFieldId}" }
            },
            projectFieldMappings = Array.Empty<object>()
        };

        var createDto = new CreateFormDto
        {
            Name = "MultiSelect Edge Cases Form",
            FieldsJson = JsonSerializer.Serialize(fields),
            FieldMappingsJson = JsonSerializer.Serialize(mappings),
            ActionType = "task",
            AworkProjectId = IntegrationTestFactory.AworkProjectId,
            AworkTypeOfWorkId = IntegrationTestFactory.AworkTypeOfWorkId,
            IsActive = true
        };

        var createResponse = await authedClient.PostAsJsonAsync("/api/forms", createDto);
        createResponse.EnsureSuccessStatusCode();
        var created = await createResponse.Content.ReadFromJsonAsync<FormDetailDto>();
        Assert.NotNull(created);

        var setCustomFieldsPath = $"/api/v1/tasks/{IntegrationTestFactory.AworkCreatedTaskId}/setcustomfields";
        var priorRequestCount = (await GetAworkRequestBodiesAsync(setCustomFieldsPath, "POST")).Count;

        using var publicClient = _factory.CreateClient();
        var submitDto = new CreateSubmissionDto
        {
            Data = new Dictionary<string, object>
            {
                ["field-labels"] = new[] { "blue", "red" },
                ["field-stale"] = Guid.NewGuid().ToString()
            }
        };

        var submitResponse = await publicClient.PostAsJsonAsync($"/api/f/{created!.PublicId}/submit", submitDto);
        Assert.Equal(HttpStatusCode.Created, submitResponse.StatusCode);

        var allBodies = await GetAworkRequestBodiesAsync(setCustomFieldsPath, "POST");
        var newBodies = allBodies.Take(allBodies.Count - priorRequestCount).ToList();
        var body = Assert.Single(newBodies);
        Assert.Contains($"\"customFieldDefinitionId\":\"{IntegrationTestFactory.AworkColoredMultiSelectCustomFieldId}\"", body);
        Assert.Contains($"\"selectionOptionIdsValue\":[\"{IntegrationTestFactory.AworkColoredMultiSelectOptionBlueId}\"]", body);
        Assert.DoesNotContain(IntegrationTestFactory.AworkColoredMultiSelectOptionRedId.ToString(), body);
        Assert.DoesNotContain($"\"customFieldDefinitionId\":\"{IntegrationTestFactory.AworkEmptyMultiSelectCustomFieldId}\"", body);
    }

    private async Task<List<string>> GetAworkRequestBodiesAsync(string path, string method = "POST")
    {
        var requests = await GetAworkRequestsAsync(path, method);
        return requests.Select(request => request.Body).ToList();
    }

    private async Task<List<AworkRequestEntry>> GetAworkRequestsAsync(string path, string method = "POST")
    {
        using var client = new HttpClient { BaseAddress = new Uri(_factory.AworkAdminBaseUrl) };
        var response = await client.GetAsync("/__admin/requests");
        response.EnsureSuccessStatusCode();

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        if (!document.RootElement.TryGetProperty("requests", out var requestsElement) || requestsElement.ValueKind != JsonValueKind.Array)
            return [];

        var requests = new List<AworkRequestEntry>();
        foreach (var requestEntry in requestsElement.EnumerateArray())
        {
            if (!requestEntry.TryGetProperty("request", out var request))
                continue;

            var requestUrl = request.TryGetProperty("url", out var urlElement) ? urlElement.GetString() : null;
            var requestMethod = request.TryGetProperty("method", out var methodElement) ? methodElement.GetString() : null;
            if (!string.Equals(requestMethod, method, StringComparison.OrdinalIgnoreCase))
                continue;
            if (!string.Equals(requestUrl, path, StringComparison.Ordinal))
                continue;

            var body = request.TryGetProperty("body", out var bodyElement) ? bodyElement.GetString() : null;
            string? authorization = null;
            if (request.TryGetProperty("headers", out var headersElement) &&
                headersElement.TryGetProperty("Authorization", out var authorizationElement))
            {
                authorization = authorizationElement.ValueKind switch
                {
                    JsonValueKind.String => authorizationElement.GetString(),
                    JsonValueKind.Array => authorizationElement.EnumerateArray()
                        .Select(v => v.GetString())
                        .FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)),
                    JsonValueKind.Object when authorizationElement.TryGetProperty("values", out var valuesElement) &&
                        valuesElement.ValueKind == JsonValueKind.Array => valuesElement.EnumerateArray()
                            .Select(v => v.GetString())
                            .FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)),
                    _ => null
                };
            }

            requests.Add(new AworkRequestEntry(body ?? string.Empty, authorization));
        }

        return requests;
    }

    private static string? GetJsonStringProperty(string json, string propertyName)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.TryGetProperty(propertyName, out var property)
            ? property.GetString()
            : null;
    }

    private sealed record AworkRequestEntry(string Body, string? Authorization);
}
