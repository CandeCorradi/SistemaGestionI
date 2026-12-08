using SistemaGestion.Application.Facturacion.Dtos;

namespace SistemaGestion.Application.Facturacion.Abstractions;

/// <summary>
/// Genera el PDF de una factura simulada a partir de su snapshot
/// (functional-spec §20, BR-130/BR-141). La implementación vive en
/// Infrastructure para no acoplar Application a una librería de PDF.
/// </summary>
public interface IFacturaPdfGenerator
{
    byte[] Generate(FacturaDto factura);
}
