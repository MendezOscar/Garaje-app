using System.Globalization;
using Garaj.Application.Sales;
using Garaj.Domain.Enums;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Garaj.Infrastructure.Documents;

/// <summary>
/// La carta de venta de un vehículo: la constancia que el comprador se lleva para el traspaso.
/// </summary>
/// <remarks>
/// No es un documento fiscal y a propósito no se le parece: no lleva CAI, ni rango autorizado,
/// ni la palabra «factura». Lo que ampara el impuesto es la factura de esa misma venta; esto
/// dice quién le vendió qué a quién, que es lo que piden en la oficina del traspaso.
///
/// Se genera al vuelo y no se guarda: la venta y el vehículo son las filas de la base, y este
/// papel solo su presentación. Así corregir el VIN del vehículo corrige también la carta.
/// </remarks>
public static class SaleLetterPdf
{
    private static readonly CultureInfo Culture = new("es-HN");

    /// <param name="logo">PNG del logo del taller, o null.</param>
    public static byte[] Render(
        SaleLetterDto carta, string tenantName, string? legalName, string? taxId,
        string? address, string? phone, byte[]? logo = null)
    {
        var vendedor = string.IsNullOrWhiteSpace(legalName) ? tenantName : legalName.Trim();

        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.Letter);
                page.Margin(2.2f, Unit.Centimetre);
                page.DefaultTextStyle(x => x.FontSize(11).FontColor(Colors.Grey.Darken4));

                page.Content().Column(todo =>
                {
                    Encabezado(todo, vendedor, taxId, address, phone, logo);

                    todo.Item().PaddingTop(14).Text("Hacemos constar que hemos vendido a:");

                    Bloque(todo, "Datos del cliente", bloque =>
                    {
                        Par(bloque,
                            ("Cliente", carta.CustomerName),
                            ("Dirección", carta.CustomerAddress));
                        Par(bloque,
                            ("DNI", carta.CustomerDocumentId),
                            ("Teléfono", carta.CustomerPhone));
                        Par(bloque, ("RTN", carta.CustomerTaxId), (null, null));
                    });

                    var que = carta.VehicleType == VehicleType.Motorcycle
                        ? "Datos de la motocicleta"
                        : "Datos del vehículo";

                    Bloque(todo, que, bloque =>
                    {
                        Par(bloque, ("Marca", carta.Brand), ("VIN", carta.Vin));
                        Par(bloque, ("Modelo", carta.Model), ("Motor", carta.EngineNumber));
                        Par(bloque, ("Cilindraje", carta.Displacement), ("Placa", carta.Plate));
                        Par(bloque,
                            ("Color", carta.Color),
                            ("Año", carta.Year?.ToString(Culture)));
                    });

                    Bloque(todo, "Datos de la venta", bloque =>
                    {
                        Dato(bloque, "Fecha", carta.SaleDate.ToString("dd/MM/yyyy", Culture));
                        Dato(bloque, "Precio", Money(carta.Total, carta.Currency));
                        Dato(bloque, "Pago", PaymentLabel(carta.PaymentMethod));

                        // La nota de la venta es donde cabe lo que no tiene campo: «motocicleta
                        // tipo automática», «se entrega con casco». Sale tal cual se escribió.
                        if (!string.IsNullOrWhiteSpace(carta.Notes))
                            bloque.Item().PaddingTop(2).Text(carta.Notes.Trim());
                    });

                    todo.Item().PaddingTop(10).LineHorizontal(0.75f).LineColor(Colors.Grey.Lighten1);

                    todo.Item().PaddingTop(28).AlignCenter().Text("ATENTAMENTE");
                    todo.Item().PaddingTop(4).AlignCenter().Text(vendedor);

                    Firmas(todo, vendedor, carta.CustomerName);

                    // El número de la venta, chiquito y al pie: es por dónde se vuelve a ella.
                    todo.Item().PaddingTop(22).AlignCenter()
                        .Text($"Venta {carta.Number}")
                        .FontSize(8).FontColor(Colors.Grey.Darken1);
                });
            });
        });

        return document.GeneratePdf();
    }

    private static void Encabezado(
        ColumnDescriptor todo, string vendedor, string? taxId, string? address, string? phone,
        byte[]? logo)
    {
        todo.Item().Row(row =>
        {
            if (logo is not null)
                row.ConstantItem(64).Height(48).AlignMiddle().Image(logo).FitArea();

            row.RelativeItem().PaddingLeft(logo is null ? 0 : 10).Column(column =>
            {
                column.Item().Text(vendedor).FontSize(13).Bold();

                if (!string.IsNullOrWhiteSpace(taxId)) column.Item().PaddingTop(4).Text(taxId);
                if (!string.IsNullOrWhiteSpace(address)) column.Item().PaddingTop(4).Text(address);
                if (!string.IsNullOrWhiteSpace(phone)) column.Item().PaddingTop(4).Text($"Tel. {phone}");
            });
        });

        todo.Item().PaddingTop(12).LineHorizontal(0.75f).LineColor(Colors.Grey.Lighten1);
    }

    /// <summary>Un apartado con su título y su raya debajo, como el papel que ya usaban.</summary>
    private static void Bloque(ColumnDescriptor todo, string titulo, Action<ColumnDescriptor> cuerpo)
    {
        todo.Item().PaddingTop(16).Text(titulo).Bold();

        todo.Item().PaddingTop(8).Column(cuerpo);

        todo.Item().PaddingTop(16).LineHorizontal(0.75f).LineColor(Colors.Grey.Lighten1);
    }

    /// <summary>Dos datos en una línea, como están en el papel: etiqueta y valor, a dos columnas.</summary>
    private static void Par(
        ColumnDescriptor bloque, (string? Rotulo, string? Valor) izquierda,
        (string? Rotulo, string? Valor) derecha)
    {
        bloque.Item().PaddingBottom(6).Row(row =>
        {
            row.RelativeItem().Element(celda => Celda(celda, izquierda));
            row.RelativeItem().Element(celda => Celda(celda, derecha));
        });
    }

    private static void Celda(IContainer celda, (string? Rotulo, string? Valor) dato)
    {
        if (dato.Rotulo is null)
        {
            celda.Text(string.Empty);
            return;
        }

        // El rótulo va aunque el dato falte: una moto sin placa todavía no tiene, y el renglón
        // vacío es justo donde se escribe a mano cuando haga falta.
        celda.Text(texto =>
        {
            texto.Span($"{dato.Rotulo}: ").FontColor(Colors.Grey.Darken2);
            texto.Span(string.IsNullOrWhiteSpace(dato.Valor) ? string.Empty : dato.Valor.Trim());
        });
    }

    private static void Dato(ColumnDescriptor bloque, string rotulo, string valor)
    {
        bloque.Item().PaddingBottom(6).Text(texto =>
        {
            texto.Span($"{rotulo}: ").FontColor(Colors.Grey.Darken2);
            texto.Span(valor);
        });
    }

    /// <summary>
    /// Las dos firmas. La del comprador va porque la carta es la prueba de que él la recibió:
    /// sin ella es un papel que el taller se firmó a sí mismo.
    /// </summary>
    private static void Firmas(ColumnDescriptor todo, string vendedor, string comprador)
    {
        todo.Item().PaddingTop(56).Row(row =>
        {
            row.RelativeItem().Column(column =>
            {
                column.Item().LineHorizontal(0.75f).LineColor(Colors.Grey.Darken2);
                column.Item().PaddingTop(4).AlignCenter().Text(vendedor).FontSize(9);
                column.Item().AlignCenter().Text("Vendedor").FontSize(8)
                    .FontColor(Colors.Grey.Darken1);
            });

            row.ConstantItem(40);

            row.RelativeItem().Column(column =>
            {
                column.Item().LineHorizontal(0.75f).LineColor(Colors.Grey.Darken2);
                column.Item().PaddingTop(4).AlignCenter().Text(comprador).FontSize(9);
                column.Item().AlignCenter().Text("Comprador").FontSize(8)
                    .FontColor(Colors.Grey.Darken1);
            });
        });
    }

    private static string Money(decimal value, string currency) =>
        $"{Symbol(currency)} {value.ToString("N2", Culture)}";

    private static string Symbol(string currency) => currency switch
    {
        "HNL" => "L",
        "USD" => "$",
        _ => currency
    };

    private static string PaymentLabel(PaymentMethod method) => method switch
    {
        PaymentMethod.Cash => "Efectivo",
        PaymentMethod.Card => "Tarjeta",
        PaymentMethod.Transfer => "Transferencia",
        _ => "Otro"
    };
}
