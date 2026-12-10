using Backend.Data;
using Backend.Data.Entities;
using Backend.Forms;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Backend.Tests;

public class FormsServiceTests : IDisposable
{
    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly FormsService _formsService;
    private readonly Guid _testUserId = Guid.NewGuid();
    private readonly Guid _sameWorkspaceUserId = Guid.NewGuid();
    private readonly Guid _workspaceId = Guid.NewGuid();
    private readonly Guid _otherWorkspaceUserId = Guid.NewGuid();
    private readonly Guid _otherWorkspaceId = Guid.NewGuid();

    public FormsServiceTests()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        _dbFactory = new TestDbContextFactory(options);
        _formsService = new FormsService(_dbFactory);

        // Create test user
        using var db = _dbFactory.CreateDbContext();
        db.Users.Add(new User
        {
            Id = _testUserId,
            Email = "test@example.com",
            Name = "Test User",
            AworkUserId = Guid.NewGuid(),
            AworkWorkspaceId = _workspaceId,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        });
        db.Users.Add(new User
        {
            Id = _sameWorkspaceUserId,
            Email = "teammate@example.com",
            Name = "Teammate User",
            AworkUserId = Guid.NewGuid(),
            AworkWorkspaceId = _workspaceId,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        });
        db.Users.Add(new User
        {
            Id = _otherWorkspaceUserId,
            Email = "other@example.com",
            Name = "Other User",
            AworkUserId = Guid.NewGuid(),
            AworkWorkspaceId = _otherWorkspaceId,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        });
        db.SaveChanges();
    }

    public void Dispose() => GC.SuppressFinalize(this);

    [Fact]
    public void CreateForm_WithValidData_ReturnsFormWithId()
    {
        var dto = new CreateFormDto { Name = "Test Form", Description = "Test Description" };
        var result = _formsService.CreateForm(dto, _testUserId);

        Assert.NotNull(result);
        Assert.True(result.Id > 0);
        Assert.Equal("Test Form", result.Name);
        Assert.Equal("Test Description", result.Description);
        Assert.NotEqual(Guid.Empty, result.PublicId);
        Assert.Equal(_testUserId, result.CreatedBy);
        Assert.Equal(_testUserId, result.UpdatedBy);
        Assert.True(result.IsSharedWithWorkspace);
        Assert.True(result.IsActive);
    }

    [Fact]
    public void CreateForm_GeneratesUniquePublicId()
    {
        var form1 = _formsService.CreateForm(new CreateFormDto { Name = "Form 1" }, _testUserId);
        var form2 = _formsService.CreateForm(new CreateFormDto { Name = "Form 2" }, _testUserId);

        Assert.NotEqual(form1.PublicId, form2.PublicId);
    }

    [Fact]
    public void WatcherOptOut_DefaultsToFalseAndSurvivesUpdateAndDuplication()
    {
        var created = _formsService.CreateForm(new CreateFormDto { Name = "Watcher Form" }, _testUserId);
        Assert.False(created.SkipCreatorAsWatcher);

        var updated = _formsService.UpdateForm(created.Id, new UpdateFormDto
        {
            Name = created.Name,
            SkipCreatorAsWatcher = true
        }, _testUserId);
        Assert.NotNull(updated);
        Assert.True(updated.SkipCreatorAsWatcher);
        Assert.True(_formsService.GetFormById(created.Id, _testUserId)!.SkipCreatorAsWatcher);

        var duplicate = _formsService.DuplicateForm(created.Id, _testUserId);
        Assert.NotNull(duplicate);
        Assert.True(duplicate.SkipCreatorAsWatcher);
    }

    [Fact]
    public void GetFormById_WithExistingForm_ReturnsForm()
    {
        var created = _formsService.CreateForm(new CreateFormDto { Name = "Test Form" }, _testUserId);
        var result = _formsService.GetFormById(created.Id, _testUserId);

        Assert.NotNull(result);
        Assert.Equal(created.Id, result.Id);
        Assert.Equal("Test Form", result.Name);
    }

    [Fact]
    public void GetFormById_WithNonExistingForm_ReturnsNull()
    {
        var result = _formsService.GetFormById(9999, _testUserId);
        Assert.Null(result);
    }

    [Fact]
    public void GetFormById_WithWrongUser_ReturnsNull()
    {
        var created = _formsService.CreateForm(new CreateFormDto { Name = "Test Form" }, _testUserId);
        var result = _formsService.GetFormById(created.Id, _otherWorkspaceUserId);
        Assert.Null(result);
    }

    [Fact]
    public void GetFormsByUser_ReturnsUserForms()
    {
        var fieldsJson = "[{\"id\":\"field-1\",\"type\":\"select\",\"label\":\"Art\",\"options\":[{\"label\":\"Störung\",\"value\":\"option1\"}]}]";
        _formsService.CreateForm(new CreateFormDto { Name = "Form 1", FieldsJson = fieldsJson }, _testUserId);
        _formsService.CreateForm(new CreateFormDto { Name = "Form 2" }, _testUserId);

        var result = _formsService.GetFormsByUser(_testUserId);
        Assert.Equal(2, result.Count);
        Assert.Contains(result, form => form.Name == "Form 1" && form.FieldsJson == fieldsJson);
    }

    [Fact]
    public void GetFormsByUser_WithNoForms_ReturnsEmptyList()
    {
        var result = _formsService.GetFormsByUser(_otherWorkspaceUserId);
        Assert.Empty(result);
    }

    [Fact]
    public void UpdateForm_WithValidData_UpdatesForm()
    {
        var created = _formsService.CreateForm(new CreateFormDto { Name = "Original Name" }, _testUserId);
        var result = _formsService.UpdateForm(created.Id, new UpdateFormDto { Name = "Updated Name" }, _sameWorkspaceUserId);

        Assert.NotNull(result);
        Assert.Equal("Updated Name", result.Name);
        Assert.Equal(_sameWorkspaceUserId, result.UpdatedBy);
    }

    [Fact]
    public void UpdateForm_WithNonExistingForm_ReturnsNull()
    {
        var result = _formsService.UpdateForm(9999, new UpdateFormDto { Name = "Updated Name" }, _testUserId);
        Assert.Null(result);
    }

    [Fact]
    public void UpdateForm_FullPut_AllowsClearingDescription()
    {
        var created = _formsService.CreateForm(new CreateFormDto { Name = "Original Name", Description = "Original Description" }, _testUserId);
        var result = _formsService.UpdateForm(created.Id, new UpdateFormDto { Name = "Updated Name", Description = null }, _testUserId);

        Assert.NotNull(result);
        Assert.Equal("Updated Name", result.Name);
        Assert.Null(result.Description);
    }

    [Fact]
    public void UpdateForm_CanClearAworkAssignees()
    {
        var assigneeIds = new List<Guid> { Guid.NewGuid(), Guid.NewGuid() };
        var created = _formsService.CreateForm(new CreateFormDto
        {
            Name = "Assignee Form",
            AworkAssigneeIds = assigneeIds
        }, _testUserId);
        Assert.Equal(assigneeIds, created.AworkAssigneeIds);

        var result = _formsService.UpdateForm(
            created.Id,
            new UpdateFormDto
            {
                Name = created.Name,
                Description = created.Description,
                NameTranslations = created.NameTranslations,
                DescriptionTranslations = created.DescriptionTranslations,
                FieldsJson = created.FieldsJson,
                ActionType = created.ActionType,
                AworkProjectId = created.AworkProjectId,
                AworkProjectTypeId = created.AworkProjectTypeId,
                AworkTaskListId = created.AworkTaskListId,
                AworkTaskStatusId = created.AworkTaskStatusId,
                AworkTypeOfWorkId = created.AworkTypeOfWorkId,
                AworkAssigneeIds = [],
                AworkTaskIsPriority = created.AworkTaskIsPriority,
                AworkTaskTag = created.AworkTaskTag,
                FieldMappingsJson = created.FieldMappingsJson,
                PrimaryColor = created.PrimaryColor,
                BackgroundColor = created.BackgroundColor,
                LogoUrl = created.LogoUrl,
                IsSharedWithWorkspace = created.IsSharedWithWorkspace,
                IsActive = created.IsActive
            },
            _testUserId);

        Assert.NotNull(result);
        Assert.Empty(result.AworkAssigneeIds);
    }

    [Fact]
    public void DeleteForm_WithExistingForm_ReturnsDeleted()
    {
        var created = _formsService.CreateForm(new CreateFormDto { Name = "Test Form" }, _testUserId);
        var result = _formsService.DeleteForm(created.Id, _testUserId);

        Assert.Equal(DeleteFormResult.Deleted, result);
        Assert.Null(_formsService.GetFormById(created.Id, _testUserId));
    }

    [Fact]
    public void DeleteForm_WithNonExistingForm_ReturnsNotFound()
    {
        var result = _formsService.DeleteForm(9999, _testUserId);
        Assert.Equal(DeleteFormResult.NotFound, result);
    }

    [Fact]
    public void DeleteForm_WithWrongWorkspaceUser_ReturnsNotFound()
    {
        var created = _formsService.CreateForm(new CreateFormDto { Name = "Test Form" }, _testUserId);
        var result = _formsService.DeleteForm(created.Id, _otherWorkspaceUserId);

        Assert.Equal(DeleteFormResult.NotFound, result);
        Assert.NotNull(_formsService.GetFormById(created.Id, _testUserId));
    }

    [Fact]
    public void DeleteForm_WithSameWorkspaceTeammate_ReturnsForbidden()
    {
        var created = _formsService.CreateForm(new CreateFormDto { Name = "Test Form" }, _testUserId);
        var result = _formsService.DeleteForm(created.Id, _sameWorkspaceUserId);

        Assert.Equal(DeleteFormResult.Forbidden, result);
        Assert.NotNull(_formsService.GetFormById(created.Id, _testUserId));
    }

    [Fact]
    public void GetPublicFormByPublicId_WithExistingForm_ReturnsPublicFormDto()
    {
        var created = _formsService.CreateForm(new CreateFormDto { Name = "Public Test Form", PrimaryColor = "#FF0000" }, _testUserId);
        var result = _formsService.GetPublicFormByPublicId(created.PublicId);

        Assert.NotNull(result);
        Assert.Equal(created.PublicId, result.PublicId);
        Assert.Equal("Public Test Form", result.Name);
        Assert.Equal("#FF0000", result.PrimaryColor);
    }

    [Fact]
    public void GetPublicFormByPublicId_WithNonExistingForm_ReturnsNull()
    {
        var result = _formsService.GetPublicFormByPublicId(Guid.NewGuid());
        Assert.Null(result);
    }

    [Fact]
    public void CreateSubmission_CreatesSubmissionWithPendingStatus()
    {
        var form = _formsService.CreateForm(new CreateFormDto { Name = "Test Form" }, _testUserId);
        var dataJson = "{\"name\": \"John\", \"email\": \"john@example.com\"}";
        var result = _formsService.CreateSubmission(form.Id, dataJson);

        Assert.NotNull(result);
        Assert.True(result.Id > 0);
        Assert.Equal(form.Id, result.FormId);
        Assert.Equal(dataJson, result.DataJson);
        Assert.Equal("pending", result.Status);
    }

    [Fact]
    public void GetSubmissionsByForm_ReturnsFormSubmissions()
    {
        var form = _formsService.CreateForm(new CreateFormDto { Name = "Test Form" }, _testUserId);
        _formsService.CreateSubmission(form.Id, "{\"field1\": \"value1\"}");
        _formsService.CreateSubmission(form.Id, "{\"field2\": \"value2\"}");

        var result = _formsService.GetSubmissionsByForm(form.Id, _testUserId);
        Assert.Equal(2, result.Count);
        Assert.All(result, s => Assert.Equal("Test Form", s.FormName));
    }

    [Fact]
    public void GetSubmissionsByUser_ReturnsAllUserSubmissions()
    {
        var form1 = _formsService.CreateForm(new CreateFormDto { Name = "Form 1" }, _testUserId);
        var form2 = _formsService.CreateForm(new CreateFormDto { Name = "Form 2" }, _testUserId);
        _formsService.CreateSubmission(form1.Id, "{}");
        _formsService.CreateSubmission(form2.Id, "{}");

        var result = _formsService.GetSubmissionsByUser(_testUserId);
        Assert.Equal(2, result.Count);
    }

    [Fact]
    public void CreateForm_WithFieldsJson_StoresFields()
    {
        var fieldsJson = "[{\"id\":\"1\",\"type\":\"text\",\"label\":\"Name\"}]";
        var result = _formsService.CreateForm(new CreateFormDto { Name = "Test Form", FieldsJson = fieldsJson }, _testUserId);

        Assert.Equal(fieldsJson, result.FieldsJson);
    }

    [Fact]
    public void UpdateForm_CanToggleIsActive()
    {
        var created = _formsService.CreateForm(new CreateFormDto { Name = "Test Form" }, _testUserId);
        Assert.True(created.IsActive);

        var result = _formsService.UpdateForm(created.Id, new UpdateFormDto { Name = created.Name, IsActive = false }, _testUserId);
        Assert.NotNull(result);
        Assert.False(result.IsActive);
    }

    [Fact]
    public void DuplicateForm_CreatesNewIdsAndCopiesConfiguration()
    {
        var createDto = new CreateFormDto
        {
            Name = "Original",
            Description = "Original desc",
            NameTranslations = new Dictionary<string, string> { ["de"] = "Original DE" },
            DescriptionTranslations = new Dictionary<string, string> { ["de"] = "Beschreibung DE" },
            FieldsJson = "[{\"id\":\"field-1\",\"type\":\"select\",\"label\":\"Kategorie\",\"options\":[{\"label\":\"Support\",\"value\":\"option1\"}]}]",
            ActionType = "task",
            AworkProjectId = Guid.NewGuid(),
            AworkProjectTypeId = Guid.NewGuid(),
            AworkTaskListId = Guid.NewGuid(),
            AworkTaskStatusId = Guid.NewGuid(),
            AworkTypeOfWorkId = Guid.NewGuid(),
            AworkAssigneeIds = [Guid.NewGuid()],
            AworkTaskIsPriority = true,
            AworkTaskTag = "support",
            FieldMappingsJson = "{\"taskFieldMappings\":[{\"formFieldId\":\"field-1\",\"aworkField\":\"tags\"}]}",
            PrimaryColor = "#006dfa",
            BackgroundColor = "#f8fafc",
            IsActive = true
        };

        var created = _formsService.CreateForm(createDto, _testUserId);
        var duplicated = _formsService.DuplicateForm(created.Id, _testUserId);

        Assert.NotNull(duplicated);
        Assert.NotEqual(created.Id, duplicated!.Id);
        Assert.NotEqual(created.PublicId, duplicated.PublicId);
        Assert.Equal("Original Copy", duplicated.Name);
        Assert.Equal(created.Description, duplicated.Description);
        Assert.Equal(created.NameTranslations!["de"], duplicated.NameTranslations!["de"]);
        Assert.Equal(created.DescriptionTranslations!["de"], duplicated.DescriptionTranslations!["de"]);
        Assert.Equal(created.FieldsJson, duplicated.FieldsJson);
        Assert.Equal(created.ActionType, duplicated.ActionType);
        Assert.Equal(created.AworkProjectId, duplicated.AworkProjectId);
        Assert.Equal(created.AworkProjectTypeId, duplicated.AworkProjectTypeId);
        Assert.Equal(created.AworkTaskListId, duplicated.AworkTaskListId);
        Assert.Equal(created.AworkTaskStatusId, duplicated.AworkTaskStatusId);
        Assert.Equal(created.AworkTypeOfWorkId, duplicated.AworkTypeOfWorkId);
        Assert.Equal(created.AworkAssigneeIds, duplicated.AworkAssigneeIds);
        Assert.Equal(created.AworkTaskIsPriority, duplicated.AworkTaskIsPriority);
        Assert.Equal(created.AworkTaskTag, duplicated.AworkTaskTag);
        Assert.Equal(created.FieldMappingsJson, duplicated.FieldMappingsJson);
        Assert.Equal(created.PrimaryColor, duplicated.PrimaryColor);
        Assert.Equal(created.BackgroundColor, duplicated.BackgroundColor);
        Assert.Equal(created.IsSharedWithWorkspace, duplicated.IsSharedWithWorkspace);
        Assert.Equal(_testUserId, duplicated.CreatedBy);
        Assert.Equal(_testUserId, duplicated.UpdatedBy);
        Assert.Equal(created.IsActive, duplicated.IsActive);
    }

    [Fact]
    public void GetFormsByUser_PrivateForm_IsHiddenFromTeammates()
    {
        var created = _formsService.CreateForm(new CreateFormDto
        {
            Name = "Private Form",
            IsSharedWithWorkspace = false
        }, _testUserId);

        var ownerForms = _formsService.GetFormsByUser(_testUserId);
        var teammateForms = _formsService.GetFormsByUser(_sameWorkspaceUserId);

        Assert.Contains(ownerForms, form => form.Id == created.Id);
        Assert.DoesNotContain(teammateForms, form => form.Id == created.Id);
        Assert.Null(_formsService.GetFormById(created.Id, _sameWorkspaceUserId));
    }

    [Fact]
    public void GetFormsByUser_SharedForm_IsVisibleToTeammates()
    {
        var created = _formsService.CreateForm(new CreateFormDto
        {
            Name = "Shared Form",
            IsSharedWithWorkspace = true
        }, _testUserId);

        var teammateForms = _formsService.GetFormsByUser(_sameWorkspaceUserId);
        var teammateForm = _formsService.GetFormById(created.Id, _sameWorkspaceUserId);

        Assert.Contains(teammateForms, form => form.Id == created.Id);
        Assert.NotNull(teammateForm);
        Assert.Equal(_testUserId, teammateForm!.CreatedBy);
    }

    [Fact]
    public void UpdateForm_PrivateForm_ByTeammate_ReturnsNull()
    {
        var created = _formsService.CreateForm(new CreateFormDto
        {
            Name = "Private Form",
            IsSharedWithWorkspace = false
        }, _testUserId);

        var result = _formsService.UpdateForm(created.Id, new UpdateFormDto { Name = "Nope" }, _sameWorkspaceUserId);

        Assert.Null(result);
    }

    [Fact]
    public void GetSubmissionsByUser_PrivateFormSubmissions_AreHiddenFromTeammates()
    {
        var privateForm = _formsService.CreateForm(new CreateFormDto
        {
            Name = "Private Form",
            IsSharedWithWorkspace = false
        }, _testUserId);
        var sharedForm = _formsService.CreateForm(new CreateFormDto
        {
            Name = "Shared Form",
            IsSharedWithWorkspace = true
        }, _testUserId);

        _formsService.CreateSubmission(privateForm.Id, "{\"private\":true}");
        _formsService.CreateSubmission(sharedForm.Id, "{\"shared\":true}");

        var ownerSubmissions = _formsService.GetSubmissionsByUser(_testUserId);
        var teammateSubmissions = _formsService.GetSubmissionsByUser(_sameWorkspaceUserId);

        Assert.Equal(2, ownerSubmissions.Count);
        Assert.Single(teammateSubmissions);
        Assert.Equal(sharedForm.Id, teammateSubmissions[0].FormId);
    }

    [Fact]
    public void DuplicateForm_CopiesLogoDataAndUsesNewPublicLogoUrl()
    {
        var created = _formsService.CreateForm(new CreateFormDto { Name = "Logo Source" }, _testUserId);

        using (var db = _dbFactory.CreateDbContext())
        {
            var dbForm = db.Forms.First(f => f.Id == created.Id);
            dbForm.LogoData = [1, 2, 3, 4];
            dbForm.LogoContentType = "image/png";
            dbForm.LogoUrl = $"/api/f/{created.PublicId}/logo";
            db.SaveChanges();
        }

        var duplicated = _formsService.DuplicateForm(created.Id, _testUserId);
        Assert.NotNull(duplicated);

        using var verifyDb = _dbFactory.CreateDbContext();
        var duplicatedEntity = verifyDb.Forms.First(f => f.Id == duplicated!.Id);
        Assert.Equal([1, 2, 3, 4], duplicatedEntity.LogoData);
        Assert.Equal("image/png", duplicatedEntity.LogoContentType);
        Assert.Equal($"/api/f/{duplicated.PublicId}/logo", duplicatedEntity.LogoUrl);
    }

    [Fact]
    public void DuplicateForm_WhenMultipleCopiesExist_AppendsIncrementingCounter()
    {
        var created = _formsService.CreateForm(new CreateFormDto { Name = "Original" }, _testUserId);

        var duplicate1 = _formsService.DuplicateForm(created.Id, _testUserId);
        var duplicate2 = _formsService.DuplicateForm(created.Id, _testUserId);
        var duplicate3 = _formsService.DuplicateForm(created.Id, _testUserId);

        Assert.Equal("Original Copy", duplicate1!.Name);
        Assert.Equal("Original Copy 2", duplicate2!.Name);
        Assert.Equal("Original Copy 3", duplicate3!.Name);
    }

    [Fact]
    public void ValidateTypeOfWork_NoTaskAction_ReturnsNull()
    {
        Assert.Null(FormsService.ValidateTypeOfWork(null, null, null, null));
        Assert.Null(FormsService.ValidateTypeOfWork("project", null, null, null));
    }

    [Fact]
    public void ValidateTypeOfWork_TaskActionWithDefaultTypeOfWork_ReturnsNull()
    {
        Assert.Null(FormsService.ValidateTypeOfWork("task", Guid.NewGuid(), null, null));
        Assert.Null(FormsService.ValidateTypeOfWork("both", Guid.NewGuid(), null, null));
    }

    [Fact]
    public void ValidateTypeOfWork_TaskActionWithNoTypeOfWork_ReturnsError()
    {
        var error = FormsService.ValidateTypeOfWork("task", null, null, null);
        Assert.NotNull(error);
        Assert.Contains("Type of work is required", error);
    }

    [Fact]
    public void ValidateTypeOfWork_TaskActionWithRequiredFieldMapping_ReturnsNull()
    {
        var mappings = "{\"taskFieldMappings\":[{\"formFieldId\":\"field-1\",\"aworkField\":\"typeOfWork\"}]}";
        var fields = "[{\"id\":\"field-1\",\"type\":\"select\",\"label\":\"Type\",\"required\":true}]";

        Assert.Null(FormsService.ValidateTypeOfWork("task", null, mappings, fields));
    }

    [Fact]
    public void ValidateTypeOfWork_TaskActionWithNonRequiredFieldMapping_ReturnsError()
    {
        var mappings = "{\"taskFieldMappings\":[{\"formFieldId\":\"field-1\",\"aworkField\":\"typeOfWork\"}]}";
        var fields = "[{\"id\":\"field-1\",\"type\":\"select\",\"label\":\"Type\",\"required\":false}]";

        var error = FormsService.ValidateTypeOfWork("task", null, mappings, fields);
        Assert.NotNull(error);
        Assert.Contains("must be marked as required", error);
    }

    [Fact]
    public void ValidateTypeOfWork_TaskActionWithMappingButMissingField_ReturnsError()
    {
        var mappings = "{\"taskFieldMappings\":[{\"formFieldId\":\"field-1\",\"aworkField\":\"typeOfWork\"}]}";
        var fields = "[{\"id\":\"field-2\",\"type\":\"text\",\"label\":\"Other\",\"required\":true}]";

        var error = FormsService.ValidateTypeOfWork("task", null, mappings, fields);
        Assert.NotNull(error);
        Assert.Contains("does not exist", error);
    }

    [Fact]
    public void UpdateForm_SetTaskActionWithoutTypeOfWork_ThrowsValidation()
    {
        // Create a form without task action
        var created = _formsService.CreateForm(new CreateFormDto { Name = "Test" }, _testUserId);

        // Try to set actionType=task without providing a typeOfWorkId
        Assert.Throws<ValidationException>(() =>
            _formsService.UpdateForm(created.Id, new UpdateFormDto { Name = created.Name, ActionType = "task" }, _testUserId));
    }
}

internal class TestDbContextFactory : IDbContextFactory<AppDbContext>
{
    private readonly DbContextOptions<AppDbContext> _options;

    public TestDbContextFactory(DbContextOptions<AppDbContext> options) => _options = options;

    public AppDbContext CreateDbContext() => new(_options);
}
