using Xunit;

namespace GestionCitas.Api.Tests;

public class FollowUpPlanSqlSchemaTests
{
    [Fact]
    public async Task Script_DefinesRequiredRelationsVisibilityAndIndexes()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "SqlScripts",
            "18_plan_seguimiento.sql");
        var sql = await File.ReadAllTextAsync(path);

        Assert.Contains("CREATE TABLE dbo.FollowUpPlans", sql);
        Assert.Contains("COL_LENGTH(N'dbo.FollowUpPlans', N'MedicalRecordId')", sql);
        Assert.Contains("FROM sys.partitions", sql);
        Assert.Contains(";THROW 51021", sql);
        Assert.Contains("DROP TABLE dbo.FollowUpPlans", sql);
        Assert.Contains("FK_FollowUpPlans_MedicalRecords", sql);
        Assert.Contains("FK_FollowUpPlans_Appointments", sql);
        Assert.Contains("FK_FollowUpPlans_Users", sql);
        Assert.Contains("FK_FollowUpPlans_Professionals", sql);
        Assert.Contains("IsVisibleToPatient BIT NOT NULL", sql);
        Assert.Contains("UX_FollowUpPlans_MedicalRecordId", sql);
        Assert.Contains("UX_FollowUpPlans_AppointmentId", sql);
        Assert.Contains("IX_FollowUpPlans_Patient_Visibility_CreatedAt", sql);
    }
}
