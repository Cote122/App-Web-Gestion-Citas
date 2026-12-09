namespace GestionCitas.Api.Dtos;

// HU-29 y HU-30: solo totales; no incluye datos de pacientes ni información clínica.
public record StatusTotalsDto(int Total, int Confirmadas, int Atendidas, int Canceladas, int Reprogramadas);

public record SpecialtyTotalsDto(Guid SpecialtyId, string SpecialtyName, StatusTotalsDto Totals);

public record AppointmentStatisticsDto(DateOnly From, DateOnly To, StatusTotalsDto Totals, IReadOnlyList<SpecialtyTotalsDto> BySpecialty);
