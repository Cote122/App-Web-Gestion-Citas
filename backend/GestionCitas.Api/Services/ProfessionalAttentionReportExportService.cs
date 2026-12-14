using System.Globalization;
using ClosedXML.Excel;
using GestionCitas.Api.Dtos.ProfessionalReports;

namespace GestionCitas.Api.Services;

public sealed class ProfessionalAttentionReportExportService
{
    private static readonly TimeSpan PeruOffset = TimeSpan.FromHours(-5);
    private static readonly CultureInfo PeruCulture = CultureInfo.GetCultureInfo("es-PE");

    public byte[] GenerateExcel(ProfessionalAttentionReportExportDataDto report)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Atenciones");

        sheet.Cell(1, 1).Value = "REPORTE DE ATENCIONES";
        sheet.Range(1, 1, 1, 7).Merge();
        sheet.Range(1, 1, 1, 7).Style.Font.Bold = true;
        sheet.Range(1, 1, 1, 7).Style.Font.FontSize = 16;
        sheet.Range(1, 1, 1, 7).Style.Font.FontColor = XLColor.White;
        sheet.Range(1, 1, 1, 7).Style.Fill.BackgroundColor = XLColor.FromHtml("#0F2948");
        sheet.Range(1, 1, 1, 7).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        sheet.Row(1).Height = 30;

        sheet.Cell(2, 1).Value = $"Profesional: {report.ProfessionalName}";
        sheet.Range(2, 1, 2, 7).Merge();
        sheet.Cell(3, 1).Value = $"Especialidad: {report.SpecialtyName}";
        sheet.Range(3, 1, 3, 7).Merge();
        sheet.Cell(4, 1).Value = $"Periodo: {report.StartDate:dd/MM/yyyy} al {report.EndDate:dd/MM/yyyy}";
        sheet.Range(4, 1, 4, 7).Merge();
        sheet.Cell(5, 1).Value = $"Total de atenciones: {report.Summary.TotalAttentions}  |  Pacientes únicos: {report.Summary.UniquePatients}  |  Promedio diario: {report.Summary.AveragePerDay:N2}";
        sheet.Range(5, 1, 5, 7).Merge();

        var headers = new[]
        {
            "Fecha de atención", "Código", "Paciente", "Especialidad",
            "Consultorio", "Motivo de consulta", "Diagnóstico"
        };

        const int headerRow = 7;
        for (var column = 0; column < headers.Length; column++)
            sheet.Cell(headerRow, column + 1).Value = headers[column];

        var headerRange = sheet.Range(headerRow, 1, headerRow, headers.Length);
        headerRange.Style.Font.Bold = true;
        headerRange.Style.Font.FontColor = XLColor.White;
        headerRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#2563EB");
        headerRange.Style.Alignment.WrapText = true;

        var row = headerRow + 1;
        foreach (var item in report.Items)
        {
            sheet.Cell(row, 1).Value = item.AttentionDate.ToOffset(PeruOffset).DateTime;
            sheet.Cell(row, 1).Style.DateFormat.Format = "dd/mm/yyyy hh:mm";
            sheet.Cell(row, 2).Value = item.AppointmentCode;
            sheet.Cell(row, 3).Value = item.PatientName;
            sheet.Cell(row, 4).Value = item.Specialty;
            sheet.Cell(row, 5).Value = item.Office;
            sheet.Cell(row, 6).Value = item.Reason ?? "—";
            sheet.Cell(row, 7).Value = item.Diagnosis ?? "—";
            sheet.Range(row, 1, row, headers.Length).Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
            sheet.Cell(row, 6).Style.Alignment.WrapText = true;
            sheet.Cell(row, 7).Style.Alignment.WrapText = true;
            row++;
        }

        sheet.SheetView.FreezeRows(headerRow);
        sheet.Range(headerRow, 1, Math.Max(headerRow, row - 1), headers.Length).SetAutoFilter();
        sheet.Column(1).Width = 20;
        sheet.Column(2).Width = 16;
        sheet.Column(3).Width = 28;
        sheet.Column(4).Width = 22;
        sheet.Column(5).Width = 20;
        sheet.Column(6).Width = 38;
        sheet.Column(7).Width = 38;
        sheet.Style.Font.FontName = "Aptos";
        sheet.Style.Font.FontSize = 10;

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }
}
