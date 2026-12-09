namespace GestionCitas.Api.Dtos;

// HU-33: consulta de la bitácora de auditoría.
public record AuditLogDto(Guid Id, DateTimeOffset CreatedAt, string? UserName, string? UserRole, string Category, string Action, string Detail);

public record AuditPageDto(IReadOnlyList<AuditLogDto> Items, int Total, int Page, int PageSize);

public class AuditFilter
{
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public string? Category { get; set; }
    public string? Search { get; set; }
    public int Page { get; set; } = 1;
}
