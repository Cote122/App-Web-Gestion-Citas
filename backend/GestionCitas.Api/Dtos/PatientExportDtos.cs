namespace GestionCitas.Api.Dtos;

// HU-31: solo datos operativos del paciente. Nada clínico ni la contraseña.
public record AdminPatientDto(
    Guid Id,
    string Dni,
    string FullName,
    string Email,
    string? Phone,
    DateTimeOffset CreatedAt,
    bool IsActive,
    int AppointmentCount);

public sealed class AdminPatientFilter
{
    // Busca en nombre, DNI o correo.
    public string? Search { get; init; }

    // "active", "inactive" o vacío (todos).
    public string? Status { get; init; }

    // Fecha de registro (hora de Perú).
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }
}
