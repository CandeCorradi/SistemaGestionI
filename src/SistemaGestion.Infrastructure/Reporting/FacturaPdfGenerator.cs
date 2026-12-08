using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SistemaGestion.Application.Facturacion.Abstractions;
using SistemaGestion.Application.Facturacion.Dtos;
using SistemaGestion.Domain.Enums;

namespace SistemaGestion.Infrastructure.Reporting;

/// <summary>
/// PDF de una factura simulada. Usa el snapshot de la factura (número,
/// cliente, total y nota) y marca explícitamente que no es un comprobante
/// fiscal (BR-130/BR-141).
/// </summary>
public sealed class FacturaPdfGenerator : IFacturaPdfGenerator
{
    public FacturaPdfGenerator()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public byte[] Generate(FacturaDto factura)
    {
        var cultura = CultureInfo.GetCultureInfo("es-AR");
        var fecha = ToLocal(factura.IssueDate);

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(40);
                page.DefaultTextStyle(text => text.FontSize(10));

                page.Header().Column(column =>
                {
                    column.Item().Text("MUEBLERÍA CORRADI").FontSize(20).Bold();
                    column.Item().Text("Sistema de Gestión").FontSize(9)
                        .FontColor(Colors.Grey.Darken1);

                    column.Item().PaddingTop(14).Row(row =>
                    {
                        row.RelativeItem().Text("FACTURA SIMULADA")
                            .FontSize(14).Bold();
                        row.RelativeItem().AlignRight()
                            .Text($"N.º {factura.Number}").FontSize(12).Bold();
                    });
                });

                page.Content().PaddingVertical(18).Column(column =>
                {
                    column.Item().Row(row =>
                    {
                        row.RelativeItem().Column(left =>
                        {
                            left.Item().Text("Cliente").FontSize(8)
                                .FontColor(Colors.Grey.Darken1);
                            left.Item().Text(factura.CustomerName).Bold();
                            if (!string.IsNullOrWhiteSpace(factura.CustomerEmail))
                            {
                                left.Item().Text(factura.CustomerEmail!).FontSize(9);
                            }
                        });

                        row.RelativeItem().AlignRight().Column(right =>
                        {
                            right.Item().Text("Emisión").FontSize(8)
                                .FontColor(Colors.Grey.Darken1);
                            right.Item().Text(fecha.ToString("dd/MM/yyyy HH:mm", cultura));
                            right.Item().Text($"Pedido #{factura.OrderId}").FontSize(9);
                            right.Item().Text(
                                factura.Status == EstadoFactura.Emitida
                                    ? "Estado: Emitida"
                                    : "Estado: Anulada").FontSize(9);
                        });
                    });

                    column.Item().PaddingTop(20).Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.RelativeColumn(4);
                            columns.RelativeColumn(1);
                        });

                        table.Header(header =>
                        {
                            header.Cell().Background(Colors.Grey.Lighten3)
                                .Padding(6).Text("Concepto").Bold();
                            header.Cell().Background(Colors.Grey.Lighten3)
                                .Padding(6).AlignRight().Text("Importe").Bold();
                        });

                        table.Cell().Padding(6)
                            .Text($"Factura del pedido #{factura.OrderId}");
                        table.Cell().Padding(6).AlignRight()
                            .Text($"{factura.Total.ToString("N2", cultura)} ARS");
                    });

                    column.Item().PaddingTop(12).AlignRight()
                        .Text($"TOTAL: {factura.Total.ToString("N2", cultura)} ARS")
                        .FontSize(14).Bold();

                    if (!string.IsNullOrWhiteSpace(factura.Notes))
                    {
                        column.Item().PaddingTop(16).Text("Notas").FontSize(8)
                            .FontColor(Colors.Grey.Darken1);
                        column.Item().Text(factura.Notes!).FontSize(9);
                    }

                    column.Item().PaddingTop(26).Text(
                            "DOCUMENTO SIMULADO. No constituye una factura fiscal " +
                            "ni un comprobante autorizado por ARCA.")
                        .FontSize(8).FontColor(Colors.Red.Darken2);
                });

                page.Footer().AlignCenter()
                    .Text("Mueblería Corradi · Sistema de Gestión")
                    .FontSize(8).FontColor(Colors.Grey.Medium);
            });
        }).GeneratePdf();
    }

    private static DateTime ToLocal(DateTime utc)
    {
        try
        {
            var zone = TimeZoneInfo.FindSystemTimeZoneById(
                "America/Argentina/Buenos_Aires");
            return TimeZoneInfo.ConvertTimeFromUtc(utc, zone);
        }
        catch (TimeZoneNotFoundException)
        {
            return utc;
        }
        catch (InvalidTimeZoneException)
        {
            return utc;
        }
    }
}
