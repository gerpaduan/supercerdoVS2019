// Port de Utilidades/GenerarDocs.cs (iTextSharp) a QuestPDF -- ver docs/10-migracion-aspnet-core/
// README.md. Porta GenerarFacturaPDF (factura/ticket A4, VentasController) con el QR oficial de
// AFIP (RG 4892/2020) y GenerarPdfCtaCtePersona (extracto de cuenta corriente, FinanzasController).
//
// Pie de factura electronica (totales/regimen fiscal/QR/CAE): el original lo fija con PdfStamper al fondo de
// la ULTIMA pagina; aca se replica con ExtendVertical().AlignBottom() dentro del flujo del contenido (ver
// GenerarFacturaPDF), asi queda pegado al borde inferior de la ultima hoja A4 y no a continuacion del total.
//
// GenerateQRCode: el original usa QRCodeGenerator + System.Drawing.Bitmap (bloqueante ya señalado
// desde el plan original de la migracion -- GDI+ no corre en Linux desde .NET 6+). Aca se usa
// PngByteQRCode (bytes PNG directos, sin System.Drawing), mismo payload/URL de AFIP.
using System;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using QRCoder;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace WebCore.Services
{
    public static class GenerarDocsCore
    {
        // Port de Utilidades/GenerarDocs.cs GenerarPdfCtaCtePersona -- mismo contenido/orden,
        // sintaxis QuestPDF en vez de iTextSharp.
        // ocultarSaldo: persona de cuenta corriente reservada vista por un usuario restringido
        // (docs/DECISIONS.md, 2026-10-01): el saldo acumulado se calculo sobre todo el libro, no se muestra.
        // titulares: resumen por titular propio (2026-11-09, solo con 2 o mas titulares); su "Control fiscal" ya viene filtrado por permiso.
        // saldo: el de la cuenta (Negocio.ExtractoCtaCte.SaldoFinal); no se toma de dt porque puede venir sin las versiones anteriores.
        public static byte[] GenerarPdfCtaCtePersona(DataTable dt, DateTime fechaDesde, decimal saldo, bool ocultarSaldo = false, WebCore.Models.CtaCteTitularesVm titulares = null)
        {
            var culturaAr = new CultureInfo("es-AR");
            string persona = "";

            if (dt.Rows.Count > 0)
                persona = dt.Rows[0]["razonSocial"].ToString();

            var documento = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(20, Unit.Point);
                    page.DefaultTextStyle(x => x.FontSize(9));

                    page.Content().Column(col =>
                    {
                        col.Spacing(4);

                        col.Item().Row(row =>
                        {
                            row.RelativeItem().Text(persona).FontSize(12).Bold();
                            row.RelativeItem().AlignRight().Text(text =>
                            {
                                text.Span("Saldo: ").FontSize(12).Bold().FontColor(Colors.Grey.Medium);
                                text.Span(ocultarSaldo ? "***" : "$ " + saldo.ToString("N2", culturaAr)).FontSize(12).Bold()
                                    .FontColor(ocultarSaldo || saldo >= 0 ? Colors.Green.Darken2 : Colors.Red.Darken2);
                            });
                        });

                        col.Item().PaddingTop(4).Text("Desde: " + fechaDesde.ToString("dd/MM/yyyy"));

                        // Resumen por titular propio (solo proveedores con 2 o mas titulares). Con filtro de titular se aclara de cual es el extracto.
                        if (titulares != null && titulares.Mostrar)
                        {
                            string nombreFiltro;
                            if (titulares.IdTitularFiltro > 0 && titulares.Nombres.TryGetValue(titulares.IdTitularFiltro, out nombreFiltro))
                                col.Item().Text("Titular: " + nombreFiltro).Bold();
                            if (titulares.Resumen != null)
                                col.Item().PaddingTop(4).Element(c => ResumenPorTitularPdf(c, titulares, culturaAr));
                        }

                        col.Item().PaddingTop(6).Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                c.RelativeColumn(1.2f);
                                c.RelativeColumn(1.3f);
                                c.RelativeColumn(1.6f);
                                c.RelativeColumn(3.0f);
                                c.RelativeColumn(1.4f);
                                c.RelativeColumn(1.4f);
                                c.RelativeColumn(1.1f);
                            });

                            table.Header(h =>
                            {
                                h.Cell().Background("#F0F0F0").Padding(5).Text("Fecha").Bold();
                                h.Cell().Background("#F0F0F0").Padding(5).Text("Operacion").Bold();
                                h.Cell().Background("#F0F0F0").Padding(5).Text("Nro.Doc").Bold();
                                h.Cell().Background("#F0F0F0").Padding(5).Text("Detalle").Bold();
                                h.Cell().Background("#F0F0F0").Padding(5).AlignRight().Text("Importe").Bold();
                                h.Cell().Background("#F0F0F0").Padding(5).AlignRight().Text("Saldo").Bold();
                                h.Cell().Background("#F0F0F0").Padding(5).Text("Sucursal").Bold();
                            });

                            foreach (DataRow row in dt.Rows)
                            {
                                decimal importe = Convert.ToDecimal(row["importe"]);
                                table.Cell().Padding(5).Text(Convert.ToDateTime(row["fecha"]).ToString("dd/MM/yyyy"));
                                table.Cell().Padding(5).Text(row["tabla"].ToString());
                                table.Cell().Padding(5).Text(row["nroDoc"].ToString());
                                table.Cell().Padding(5).Text(row["detalle"].ToString());
                                table.Cell().Padding(5).AlignRight().Text(importe.ToString("N2", culturaAr))
                                    .FontColor(importe >= 0 ? Colors.Green.Darken2 : Colors.Red.Darken2);
                                table.Cell().Padding(5).AlignRight().Text(ocultarSaldo ? "***" : Convert.ToDecimal(row["Saldo"]).ToString("N2", culturaAr));
                                table.Cell().Padding(5).Text(row["Sucursal"].ToString());
                            }
                        });
                    });
                });
            });

            return documento.GeneratePdf();
        }

        // Tabla "Resumen por titular" del extracto: deuda (comprado, pagado, saldo) y, si el usuario tiene el permiso, control fiscal.
        private static void ResumenPorTitularPdf(QuestPDF.Infrastructure.IContainer contenedor, WebCore.Models.CtaCteTitularesVm titulares, CultureInfo culturaAr)
        {
            bool control = titulares.PuedeVerControlFiscal;
            var filas = titulares.Resumen.Filas.Concat(new[] { titulares.Resumen.Total }).ToList();

            contenedor.Table(tabla =>
            {
                tabla.ColumnsDefinition(c =>
                {
                    c.RelativeColumn(2f);
                    c.RelativeColumn(1.4f);
                    c.RelativeColumn(1.4f);
                    c.RelativeColumn(1.4f);
                    if (control)
                    {
                        c.RelativeColumn(1.4f);
                        c.RelativeColumn(1.4f);
                        c.RelativeColumn(1.4f);
                        c.RelativeColumn(1.4f);
                    }
                });

                tabla.Header(h =>
                {
                    h.Cell().Background("#F0F0F0").Padding(3).Text("Titular").Bold();
                    h.Cell().Background("#F0F0F0").Padding(3).AlignRight().Text("Comprado").Bold();
                    h.Cell().Background("#F0F0F0").Padding(3).AlignRight().Text("Pagado").Bold();
                    h.Cell().Background("#F0F0F0").Padding(3).AlignRight().Text("Saldo").Bold();
                    if (control)
                    {
                        h.Cell().Background("#F0F0F0").Padding(3).AlignRight().Text("Facturado neto").Bold();
                        h.Cell().Background("#F0F0F0").Padding(3).AlignRight().Text("Pag. bancarizado").Bold();
                        h.Cell().Background("#F0F0F0").Padding(3).AlignRight().Text("Pag. efectivo").Bold();
                        h.Cell().Background("#F0F0F0").Padding(3).AlignRight().Text("Fact. - banc.").Bold();
                    }
                });

                foreach (var fila in filas)
                {
                    bool esTotal = ReferenceEquals(fila, titulares.Resumen.Total);
                    tabla.Cell().Padding(3).Text(t => { var s = t.Span(fila.NombreTitular); if (esTotal) s.Bold(); });
                    tabla.Cell().Padding(3).AlignRight().Text(fila.Comprado.ToString("N2", culturaAr));
                    tabla.Cell().Padding(3).AlignRight().Text(fila.Pagado.ToString("N2", culturaAr));
                    tabla.Cell().Padding(3).AlignRight().Text(t => { var s = t.Span(fila.Saldo.ToString("N2", culturaAr)); if (esTotal) s.Bold(); });
                    if (control)
                    {
                        tabla.Cell().Padding(3).AlignRight().Text(fila.FacturadoNeto.ToString("N2", culturaAr));
                        tabla.Cell().Padding(3).AlignRight().Text(fila.PagadoBancarizado.ToString("N2", culturaAr));
                        tabla.Cell().Padding(3).AlignRight().Text(fila.PagadoEfectivo.ToString("N2", culturaAr));
                        // En rojo cuando lo pagado bancarizado supera lo facturado (la diferencia queda negativa).
                        tabla.Cell().Padding(3).AlignRight().Text(fila.DiferenciaFacturadoBancarizado.ToString("N2", culturaAr))
                            .FontColor(fila.PagadoBancarizadoExcedeFacturado ? Colors.Red.Darken2 : Colors.Black);
                    }
                }
            });
        }

        // Port de Web/Controllers/FinanzasController.cs GenerarPdfPago (recibo de pago/cobro de
        // cuenta corriente, ver docs/10-migracion-aspnet-core/PLAN-ADDOREDITPAGO.md) -- mismo
        // contenido/orden, sintaxis QuestPDF en vez de iTextSharp (que usaba directo, sin port
        // previo a diferencia de GenerarPdfCtaCtePersona). Simplificacion deliberada: el detalle
        // linea-por-linea de cheques del original (formato tabular con AjustarString/columnas
        // alineadas a mano) no se porta -- esta iteracion de AddOrEditPago no admite "Cheque"/
        // "EftvoCheque" como forma de pago (ver PLAN-ADDOREDITPAGO.md, excluido del MVP), asi que
        // ese bloque nunca se ejercita hoy. Si se agrega soporte de cheques mas adelante, agregar
        // la tabla de detalle aca tambien.
        public static byte[] GenerarPdfPago(WebCore.Models.ReciboPagoVm model)
        {
            var culturaAr = new CultureInfo("es-AR");
            string negocio = model.Empresa != null
                ? (model.Empresa.NombreFantasia ?? model.Empresa.RazonSocialAfip ?? "CarniSys")
                : "CarniSys";

            var documento = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(24, Unit.Point);
                    page.DefaultTextStyle(x => x.FontSize(9));

                    page.Content().Column(col =>
                    {
                        col.Spacing(6);

                        // ===== CABECERA =====
                        col.Item().Row(row =>
                        {
                            row.RelativeItem().Column(izq =>
                            {
                                izq.Item().Text(negocio).FontSize(20).FontColor("#AE0000");
                                izq.Item().PaddingTop(4).Text("Razón Social: " + (model.Empresa?.RazonSocialAfip ?? "")).FontSize(8);
                                izq.Item().Text(((model.Empresa?.Domicilio ?? "")) + " - " + (model.Empresa?.Ciudad ?? "")).FontSize(8);
                                // Condicion derivada del flag esRRII de la empresa, no del texto libre (queda vacio o "RRII").
                                izq.Item().Text("Cond.IVA: " + (model.Empresa == null ? "" : Entidades.EmisorFiscal.TextoCondicionIva(model.Empresa.EsRRII))).FontSize(8);
                            });

                            row.RelativeItem().AlignCenter().Column(centro =>
                            {
                                centro.Item().AlignCenter().Text("X").FontSize(35).Bold();
                                centro.Item().AlignCenter().Text("- Documento no válido como factura -").FontSize(7);
                            });

                            row.RelativeItem().AlignRight().Column(der =>
                            {
                                der.Item().AlignRight().Text("N°Recibo: " + (model.Pago.NroRecibo ?? "")).Bold();
                                der.Item().AlignRight().Text("Fecha: " + model.Pago.Fecha.ToString("dd/MM/yyyy"));
                                der.Item().AlignRight().Text(model.Empresa != null ? model.Empresa.Iibb.ToString() : "");
                                der.Item().AlignRight().Text("CUIT: " + (model.Empresa != null ? model.Empresa.Cuit.ToString() : ""));
                                der.Item().AlignRight().Text("Inicio Act.: " + (model.Empresa != null ? model.Empresa.InicioActividad.ToString("dd/MM/yyyy") : ""));
                            });
                        });

                        col.Item().LineHorizontal(1.5f).LineColor(Colors.Grey.Medium);

                        // Titulo segun la operacion: el mismo formulario sirve para pagos y para cobros.
                        col.Item().AlignCenter().Text(model.Pago.AProveedor ? "RECIBO DE PAGO" : "RECIBO DE COBRO").FontSize(13).Bold();

                        // ===== PERSONA =====
                        // Pago: la persona RECIBIO el dinero. Cobro: la persona lo ENTREGO.
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                c.RelativeColumn(1.5f);
                                c.RelativeColumn(4.5f);
                                c.RelativeColumn(1f);
                                c.RelativeColumn(2f);
                            });

                            table.Cell().Text((model.Pago.AProveedor ? "Recibió" : "Entregó") + " (" + model.PersonaEtiqueta + "):").Bold();
                            table.Cell().Text((model.Pago.Persona?.RazonSocial ?? "").ToUpperInvariant());
                            table.Cell().Text("Cond. IVA:").Bold();
                            table.Cell().Text(model.Pago.Persona?.Iva ?? "");
                            table.Cell().Text("Domicilio:").Bold();
                            table.Cell().Text((model.Pago.Persona?.Domicilio ?? "").ToUpperInvariant());
                            table.Cell().Text("CUIT:").Bold();
                            table.Cell().Text(model.Pago.Persona?.Cuit ?? "");
                        });

                        col.Item().LineHorizontal(1.5f).LineColor(Colors.Grey.Medium);

                        // ===== FORMA DE PAGO / DETALLE / IMPORTE =====
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                c.RelativeColumn(20);
                                c.RelativeColumn(60);
                                c.RelativeColumn(20);
                            });

                            table.Header(h =>
                            {
                                h.Cell().Background("#FFC8C8").Padding(4).AlignCenter().Text("Forma Pago").Bold();
                                h.Cell().Background("#FFC8C8").Padding(4).AlignCenter().Text("Detalle").Bold();
                                h.Cell().Background("#FFC8C8").Padding(4).AlignCenter().Text("Importe").Bold();
                            });

                            table.Cell().Padding(4).AlignCenter().Text(model.Pago.FormaPago ?? "");
                            table.Cell().Padding(4).Text(model.Pago.Observaciones ?? "");
                            table.Cell().Padding(4).AlignRight().Text(model.Pago.Importe.ToString("F2", CultureInfo.InvariantCulture));
                        });

                        // Conteo de billetes: va DESPUES de las observaciones (columna Detalle de la tabla de arriba).
                        if (!string.IsNullOrWhiteSpace(model.Pago.ConteoBilletes))
                        {
                            col.Item().PaddingTop(4).Column(conteo =>
                            {
                                conteo.Item().Text("Conteo de efectivo").Bold();
                                conteo.Item().Text(model.Pago.ConteoBilletes.Replace("\r\n", "\n"));
                            });
                        }

                        col.Item().AlignRight().PaddingTop(4).Text("Total: $ " + model.Pago.Importe.ToString("#,##0.00", culturaAr)).Bold();

                        if (model.TieneSaldo)
                        {
                            col.Item().AlignRight().Text("[ Saldo: $ " + model.Saldo.ToString("N2", culturaAr) + " ]");
                        }

                        col.Item().PaddingTop(6).Text(model.TipoOperacion.ToUpperInvariant() + " - " + model.DetalleOperacion).Bold();

                        if (model.Pago.Sucursal != null)
                            col.Item().Text("Sucursal: " + (model.Pago.Sucursal.SucursalNombre ?? ""));
                        if (model.Pago.CreadoPor != null)
                            col.Item().Text("Usuario: " + (model.Pago.CreadoPor.Nombre ?? ""));
                    });
                });
            });

            return documento.GeneratePdf();
        }

        // Comprobante de egreso de caja (2026-10-05, ver docs/DECISIONS.md). Mismos datos que el ticket del WinForms
        // (formAddOrEditEgresoCaja.imprimirTicket: sucursal, vendedor, id, fecha, tipo, descripcion, monto, detalle,
        // creado/modificado) + el conteo de efectivo DESPUES del detalle, con la cabecera de empresa del recibo de pago.
        public static byte[] GenerarPdfEgreso(WebCore.Models.ReciboEgresoVm model)
        {
            var culturaAr = new CultureInfo("es-AR");
            var egreso = model.Egreso;
            string negocio = model.Empresa != null
                ? (model.Empresa.NombreFantasia ?? model.Empresa.RazonSocialAfip ?? "CarniSys")
                : "CarniSys";

            var documento = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(24, Unit.Point);
                    page.DefaultTextStyle(x => x.FontSize(9));

                    page.Content().Column(col =>
                    {
                        col.Spacing(6);

                        // ===== CABECERA =====
                        col.Item().Row(row =>
                        {
                            row.RelativeItem().Column(izq =>
                            {
                                izq.Item().Text(negocio).FontSize(20).FontColor("#AE0000");
                                izq.Item().PaddingTop(4).Text("Razón Social: " + (model.Empresa?.RazonSocialAfip ?? "")).FontSize(8);
                                izq.Item().Text(((model.Empresa?.Domicilio ?? "")) + " - " + (model.Empresa?.Ciudad ?? "")).FontSize(8);
                                izq.Item().Text("CUIT: " + (model.Empresa != null ? model.Empresa.Cuit.ToString() : "")).FontSize(8);
                            });

                            row.RelativeItem().AlignRight().Column(der =>
                            {
                                der.Item().AlignRight().Text("Egreso de caja N° " + egreso.Id).Bold();
                                der.Item().AlignRight().Text("Fecha: " + egreso.Fecha.ToString("dd/MM/yyyy HH:mm:ss", culturaAr));
                                der.Item().AlignRight().Text("Sucursal: " + (model.SucursalNombre ?? ""));
                                der.Item().AlignRight().Text("Vendedor: " + (model.VendedorNombre ?? ""));
                            });
                        });

                        col.Item().LineHorizontal(1.5f).LineColor(Colors.Grey.Medium);

                        col.Item().AlignCenter().Text("EGRESO DE CAJA").FontSize(13).Bold();

                        // ===== DATOS DEL EGRESO =====
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                c.RelativeColumn(1.5f);
                                c.RelativeColumn(6f);
                            });

                            table.Cell().Text("Tipo:").Bold();
                            table.Cell().Text(egreso.TipoEgresoCaja ?? "").Bold();
                            table.Cell().Text("Descripción:").Bold();
                            table.Cell().Text(egreso.Descripcion ?? "");
                            table.Cell().Text("Monto:").Bold();
                            table.Cell().Text("$ " + egreso.Monto.ToString("#,##0.00", culturaAr)).Bold();

                            if (!string.IsNullOrWhiteSpace(egreso.Detalle))
                            {
                                table.Cell().Text("Detalle:").Bold();
                                table.Cell().Text(egreso.Detalle.Replace("\r\n", "\n"));
                            }

                            // Conteo de billetes: va DESPUES del detalle.
                            if (!string.IsNullOrWhiteSpace(egreso.ConteoBilletes))
                            {
                                table.Cell().Text("Conteo de efectivo:").Bold();
                                table.Cell().Text(egreso.ConteoBilletes.Replace("\r\n", "\n"));
                            }
                        });

                        col.Item().LineHorizontal(1.5f).LineColor(Colors.Grey.Medium);

                        col.Item().Text("Creado: " + (egreso.Creado ?? egreso.Fecha).ToString("dd/MM/yyyy HH:mm:ss", culturaAr)).FontSize(8);
                        if (egreso.Actualizado.HasValue)
                            col.Item().Text("Modificado: " + egreso.Actualizado.Value.ToString("dd/MM/yyyy HH:mm:ss", culturaAr)
                                + (string.IsNullOrWhiteSpace(model.ActualizadoPorNombre) ? "" : " por " + model.ActualizadoPorNombre)).FontSize(8);
                    });
                });
            });

            return documento.GeneratePdf();
        }

        // Comprobante del conteo de cierre que declara el cajero (pre-cierre, 2026-10-06, ver docs/DECISIONS.md).
        // Misma cabecera de empresa que el comprobante de egreso; es informativo (el cierre oficial lo confirma el encargado).
        public static byte[] GenerarPdfConteoCierre(WebCore.Models.ReciboConteoCierreVm model)
        {
            var culturaAr = new CultureInfo("es-AR");
            var cierre = model.Cierre;
            string negocio = model.Empresa != null
                ? (model.Empresa.NombreFantasia ?? model.Empresa.RazonSocialAfip ?? "CarniSys")
                : "CarniSys";
            decimal importe = Convert.ToDecimal(cierre.CajaCierreCajero ?? 0f);

            var documento = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(24, Unit.Point);
                    page.DefaultTextStyle(x => x.FontSize(9));

                    page.Content().Column(col =>
                    {
                        col.Spacing(6);

                        // ===== CABECERA =====
                        col.Item().Row(row =>
                        {
                            row.RelativeItem().Column(izq =>
                            {
                                izq.Item().Text(negocio).FontSize(20).FontColor("#AE0000");
                                izq.Item().PaddingTop(4).Text("Razón Social: " + (model.Empresa?.RazonSocialAfip ?? "")).FontSize(8);
                                izq.Item().Text(((model.Empresa?.Domicilio ?? "")) + " - " + (model.Empresa?.Ciudad ?? "")).FontSize(8);
                                izq.Item().Text("CUIT: " + (model.Empresa != null ? model.Empresa.Cuit.ToString() : "")).FontSize(8);
                            });

                            row.RelativeItem().AlignRight().Column(der =>
                            {
                                der.Item().AlignRight().Text("Caja N° " + cierre.Id).Bold();
                                der.Item().AlignRight().Text("Sucursal: " + (model.SucursalNombre ?? ""));
                                der.Item().AlignRight().Text("Cajero: " + (model.CajeroNombre ?? ""));
                                if (cierre.FechaHoraInicio.HasValue)
                                    der.Item().AlignRight().Text("Apertura: " + cierre.FechaHoraInicio.Value.ToString("dd/MM/yyyy HH:mm", culturaAr));
                                if (cierre.FechaConteoCajero.HasValue)
                                    der.Item().AlignRight().Text("Conteo: " + cierre.FechaConteoCajero.Value.ToString("dd/MM/yyyy HH:mm", culturaAr));
                            });
                        });

                        col.Item().LineHorizontal(1.5f).LineColor(Colors.Grey.Medium);

                        col.Item().AlignCenter().Text("CONTEO DE CIERRE DE CAJA").FontSize(13).Bold();
                        col.Item().AlignCenter().Text("- Documento no válido como factura -").FontSize(7);

                        // ===== IMPORTE Y DETALLE DE BILLETES =====
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                c.RelativeColumn(1.5f);
                                c.RelativeColumn(6f);
                            });

                            table.Cell().Text("Efectivo contado:").Bold();
                            table.Cell().Text("$ " + importe.ToString("#,##0.00", culturaAr)).Bold();

                            if (!string.IsNullOrWhiteSpace(cierre.ConteoBilletesCajero))
                            {
                                table.Cell().Text("Conteo de efectivo:").Bold();
                                table.Cell().Text(cierre.ConteoBilletesCajero.Replace("\r\n", "\n"));
                            }
                        });

                        col.Item().LineHorizontal(1.5f).LineColor(Colors.Grey.Medium);

                        col.Item().Text("Conteo informativo: el cierre oficial de la caja lo confirma el encargado.").FontSize(8);
                    });
                });
            });

            return documento.GeneratePdf();
        }

        // Port de Web/Controllers/HomeController.cs GenerarPdfCalculadoraBilletes -- mismo
        // contenido/orden, sintaxis QuestPDF en vez de iTextSharp (batch 7 POS, ver
        // docs/10-migracion-aspnet-core/PLAN-POS-UI.md). El armado del titulo/detalle
        // (NormalizarDetalleCalculadoraBilletes) queda en el controller, igual que el original.
        public static byte[] GenerarPdfCalculadoraBilletes(string titulo, decimal total, string detalle)
        {
            var culturaAr = new CultureInfo("es-AR");
            string tituloFinal = string.IsNullOrWhiteSpace(titulo) ? "Detalle de billetes" : titulo.Trim();

            var documento = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(36, Unit.Point);
                    page.DefaultTextStyle(x => x.FontSize(11));

                    page.Content().Column(col =>
                    {
                        col.Spacing(6);
                        col.Item().Text(tituloFinal).FontSize(16).Bold();
                        col.Item().Text(DateTime.Now.ToString("dd/MM/yyyy HH:mm:ss"));
                        col.Item().PaddingTop(6).Text("Total $: " + total.ToString("N2", culturaAr)).FontSize(12).Bold();
                        col.Item().Text("Detalles:").FontSize(12).Bold();
                        col.Item().Text(detalle ?? "");
                    });
                });
            });

            return documento.GeneratePdf();
        }

        public static byte[] GenerarFacturaPDF(Entidades.Venta venta, Entidades.FacturaElectronica factura = null)
        {
            var culturaAr = new CultureInfo("es-AR");
            bool esFacturaA = venta.TipoComprobante == 'A';
            bool agruparItemUnitario = factura != null && !string.IsNullOrWhiteSpace(factura.DescItemUnitario);
            var empresaFactura = ObtenerEmpresaFactura(venta, factura);
            // Titulares fiscales: los datos fiscales del emisor son los del comprobante (titular que facturo), no los de
            // la empresa de hoy; sin emisor guardado (factura anterior) salen de la empresa como siempre.
            var emisorFactura = ObtenerEmisorFactura(venta, factura, empresaFactura);
            byte[] qrBytes = factura != null ? GenerateQRCode(factura, venta) : null;

            var documento = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(24, Unit.Point);
                    page.DefaultTextStyle(x => x.FontSize(9));

                    page.Content().Column(col =>
                    {
                        col.Spacing(6);

                        // Factura emitida en homologacion de AFIP: marca bien visible, sin validez fiscal.
                        if (factura != null && factura.EsPrueba)
                            col.Item().Background("#B71C1C").Padding(4).AlignCenter()
                                .Text("COMPROBANTE DE PRUEBA (HOMOLOGACIÓN AFIP) — SIN VALIDEZ FISCAL").FontColor("#FFFFFF").Bold();

                        // ===== CABECERA =====
                        col.Item().Row(row =>
                        {
                            row.RelativeItem().Column(izq =>
                            {
                                izq.Item().Text(empresaFactura != null ? empresaFactura.NombreFantasia ?? "" : "").FontSize(20).FontColor("#AE0000").Bold();

                                if (venta.TipoComprobante != 'X')
                                {
                                    izq.Item().PaddingTop(6).Text("Razón Social: " + (emisorFactura.RazonSocial ?? ""));
                                    izq.Item().Text(emisorFactura.Domicilio ?? "");
                                    izq.Item().Text("Cond. IVA: " + (emisorFactura.CondicionIVA ?? ""));
                                }
                            });

                            row.RelativeItem().AlignCenter().Column(centro =>
                            {
                                if (venta.TipoComprobante == 'X')
                                {
                                    centro.Item().AlignCenter().Text("X").FontSize(34).Bold();
                                    centro.Item().AlignCenter().Text("- Documento no válido como factura -").FontSize(7);
                                }
                                else
                                {
                                    string codFactura = "COD." + (factura.CodTipoCbteAfip < 10 ? "0" + factura.CodTipoCbteAfip : factura.CodTipoCbteAfip.ToString());
                                    centro.Item().AlignCenter().Text(venta.TipoComprobante.ToString()).FontSize(34).Bold();
                                    centro.Item().AlignCenter().Text(codFactura).FontSize(7);
                                }
                            });

                            row.RelativeItem().AlignRight().Column(der =>
                            {
                                if (venta.TipoComprobante == 'X')
                                {
                                    der.Item().AlignRight().Text("N° Comprobante: " + venta.IdVenta).Bold();
                                    der.Item().AlignRight().Text("Fecha: " + venta.FechaVenta.ToString("dd/MM/yyyy"));
                                }
                                else
                                {
                                    string descComprobante = QuitarUltimoCaracterSiCorresponde(factura != null ? factura.DescTipoCbteAfip : "");
                                    der.Item().AlignRight().Text(descComprobante.ToUpper()).Bold();
                                    der.Item().AlignRight().Text("Nro.Comp.: " + (factura != null ? factura.PtoVtaAfip : "") + "-" + (factura != null ? factura.NroCbteAfip : ""));
                                    der.Item().AlignRight().Text("Fecha de Emisión: " + ((factura != null && factura.FechaEmisionAfip.HasValue) ? factura.FechaEmisionAfip.Value.Date.ToString("dd/MM/yyyy") : venta.FechaVenta.ToString("dd/MM/yyyy")));
                                    der.Item().AlignRight().Text("IIBB: " + emisorFactura.Iibb.ToString());
                                    der.Item().AlignRight().Text("CUIT: " + emisorFactura.Cuit.ToString());
                                    der.Item().AlignRight().Text("Inicio Act.: " + ((emisorFactura.InicioActividad.HasValue && emisorFactura.InicioActividad.Value != DateTime.MinValue) ? emisorFactura.InicioActividad.Value.Date.ToString("dd/MM/yyyy") : ""));
                                }
                            });
                        });

                        col.Item().LineHorizontal(1).LineColor(Colors.Grey.Medium);

                        // ===== CLIENTE =====
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                c.RelativeColumn(1.5f);
                                c.RelativeColumn(4.5f);
                                c.RelativeColumn(1.5f);
                                c.RelativeColumn(2.5f);
                            });

                            table.Cell().Text("Cliente:").Bold();
                            table.Cell().Text(factura != null ? factura.RazonSocialAFIP : venta.Persona.razonSocial);
                            table.Cell().Text("CUIT:").Bold();
                            table.Cell().Text(factura != null ? factura.NroDocAfip : venta.Persona.Cuit);

                            table.Cell().Text("Domicilio:").Bold();
                            table.Cell().Text(factura != null ? factura.DomicilioAFIP : venta.Persona.Domicilio);
                            table.Cell().Text("Cond. IVA:").Bold();
                            table.Cell().Text(factura != null ? factura.CondicionIvaAFIP : venta.Persona.Iva);

                            table.Cell().Text("Forma pago:").Bold();
                            table.Cell().Text(factura != null ? factura.FormaPago : venta.FormaPago);
                            table.Cell().AlignRight().Text(factura != null && !string.IsNullOrWhiteSpace(factura.ComprobanteAsociadoInfo) ? "Cbte Asoc:" : "").Bold();
                            table.Cell().AlignRight().Text(factura != null ? (factura.ComprobanteAsociadoInfo ?? "") : "");
                        });

                        col.Item().LineHorizontal(1).LineColor(Colors.Grey.Medium);

                        // ===== PRODUCTOS =====
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                c.RelativeColumn(6);
                                c.RelativeColumn(2);
                                c.RelativeColumn(2);
                                if (esFacturaA) c.RelativeColumn(2);
                                c.RelativeColumn(2);
                            });

                            table.Header(h =>
                            {
                                h.Cell().Background("#FFC8C8").Padding(4).Text("Descripción").Bold();
                                h.Cell().Background("#FFC8C8").Padding(4).AlignRight().Text("Cantidad").Bold();
                                h.Cell().Background("#FFC8C8").Padding(4).AlignRight().Text("Precio Un.").Bold();
                                if (esFacturaA) h.Cell().Background("#FFC8C8").Padding(4).AlignRight().Text("IVA").Bold();
                                h.Cell().Background("#FFC8C8").Padding(4).AlignRight().Text("Importe").Bold();
                            });

                            if (agruparItemUnitario)
                            {
                                decimal totalAgrupado = esFacturaA ? Convert.ToDecimal(factura.ImporteNetoGravado) : Convert.ToDecimal(factura.ImporteTotal);

                                table.Cell().Padding(4).Text(factura.DescItemUnitario);
                                table.Cell().Padding(4).AlignRight().Text("1,000");
                                table.Cell().Padding(4).AlignRight().Text(totalAgrupado.ToString("#,##0.00", culturaAr));
                                if (esFacturaA) table.Cell().Padding(4).AlignRight().Text("");
                                table.Cell().Padding(4).AlignRight().Text(totalAgrupado.ToString("#,##0.00", culturaAr));
                            }
                            else
                            {
                                foreach (var l in venta.LineasVenta)
                                {
                                    table.Cell().Padding(4).Text("[Cód. " + l.Corte.Codigo + "] " + l.Corte.corte);
                                    table.Cell().Padding(4).AlignRight().Text(l.CantKg.ToString("F3"));
                                    table.Cell().Padding(4).AlignRight().Text(l.PrecioKg.ToString("#,##0.00", culturaAr));
                                    if (esFacturaA) table.Cell().Padding(4).AlignRight().Text(l.AlicuotaIva.ToString("#,##0.00"));
                                    table.Cell().Padding(4).AlignRight().Text((l.CantKg * l.PrecioKg).ToString("#,##0.00", culturaAr));
                                }
                            }
                        });

                        string importeTexto = ConvertirMontoEnTexto(venta, factura);
                        string observaciones = ObtenerObservacionesComprobante(venta, factura);

                        if (factura == null)
                        {
                            col.Item().LineHorizontal(1).LineColor(Colors.Grey.Medium);
                            col.Item().Row(row =>
                            {
                                row.RelativeItem(5).Text(string.IsNullOrEmpty(observaciones) ? importeTexto : importeTexto + "\n-------\n" + observaciones);
                                row.RelativeItem(1).AlignRight().Text("TOTAL:").Bold();
                                row.RelativeItem(1).AlignRight().Text(venta.TotalImporte.ToString("#,##0.00", culturaAr)).Bold();
                            });
                            col.Item().LineHorizontal(1).LineColor(Colors.Grey.Medium);
                        }
                        else
                        {
                            // Pie de la factura electronica anclado al fondo de la ULTIMA hoja (el original lo fijaba con
                            // PdfStamper): ExtendVertical ocupa el espacio libre bajo el detalle y AlignBottom empuja el
                            // bloque al borde inferior. De arriba a abajo: importe en letras + totales, observaciones,
                            // y una franja con el QR de AFIP a la izquierda y la leyenda fiscal + CAE a la derecha.
                            col.Item().ExtendVertical().AlignBottom().Column(pie =>
                            {
                                pie.Spacing(6);
                                pie.Item().LineHorizontal(1).LineColor(Colors.Grey.Medium);

                                // Importe en letras (izquierda) | desglose de totales (derecha, etiqueta y valor en columnas)
                                pie.Item().Row(row =>
                                {
                                    row.RelativeItem(3).PaddingRight(12).Text(importeTexto).FontSize(8).Italic();
                                    row.RelativeItem(2).Column(totCol =>
                                    {
                                        void FilaTotal(string etiqueta, string valor, bool destacada)
                                        {
                                            totCol.Item().Row(r =>
                                            {
                                                var etiquetaTxt = r.RelativeItem().Text(etiqueta).Bold();
                                                var valorTxt = r.ConstantItem(90).AlignRight().Text(valor).Bold();
                                                if (destacada) { etiquetaTxt.FontSize(12); valorTxt.FontSize(12); }
                                            });
                                        }

                                        if (esFacturaA)
                                        {
                                            FilaTotal("Neto s/iva: $", factura.ImporteNetoGravado.ToString("#,##0.00", culturaAr), false);
                                            foreach (var item in (factura.ListaAlicuota ?? new System.Collections.Generic.List<Entidades.AlicuotaIva>()).Where(a => a.Importe > 0))
                                                FilaTotal("Iva " + item.Iva + "%: $", item.Importe.ToString("#,##0.00", culturaAr), false);
                                        }
                                        else
                                        {
                                            FilaTotal("Subtotal: $", factura.ImporteTotal.ToString("#,##0.00", culturaAr), false);
                                        }

                                        totCol.Item().PaddingTop(2).LineHorizontal(0.5f).LineColor(Colors.Grey.Medium);
                                        FilaTotal("Total: $", factura.ImporteTotal.ToString("#,##0.00", culturaAr), true);
                                    });
                                });

                                if (!string.IsNullOrWhiteSpace(observaciones))
                                    pie.Item().Text(t =>
                                    {
                                        t.DefaultTextStyle(x => x.FontSize(8));
                                        t.Span("Obs: ").Bold();
                                        t.Span(observaciones);
                                    });

                                pie.Item().LineHorizontal(0.5f).LineColor(Colors.Grey.Lighten1);

                                // QR oficial (izquierda) | leyenda fiscal y CAE (derecha, alineados al margen)
                                pie.Item().Row(row =>
                                {
                                    row.ConstantItem(100).Column(qrCol =>
                                    {
                                        if (qrBytes != null && qrBytes.Length > 0)
                                            qrCol.Item().Width(100).Height(100).Image(qrBytes);
                                    });

                                    row.RelativeItem().PaddingLeft(15).Column(der =>
                                    {
                                        der.Item().AlignRight().Text("Régimen de Transparencia Fiscal Al Consumidor (Ley 27.743)").FontSize(7);
                                        der.Item().AlignRight().Text("IVA Contenido: $ " + factura.Iva.ToString("#,##0.00", culturaAr)).FontSize(7);
                                        der.Item().PaddingTop(10).AlignRight().Text("CAE: " + factura.CAE1).FontSize(9).Bold();
                                        der.Item().AlignRight().Text("Fecha de Vencimiento del CAE: " + factura.FecVtoCAE).FontSize(8);
                                    });
                                });
                            });
                        }
                    });
                });
            });

            return documento.GeneratePdf();
        }

        public static byte[] GenerateQRCode(Entidades.FacturaElectronica factura, Entidades.Venta venta = null)
        {
            try
            {
                string data = GenerarQrUrl(factura, venta);
                if (string.IsNullOrWhiteSpace(data))
                    return null;

                var qrGenerator = new QRCodeGenerator();
                QRCodeData qrCodeData = qrGenerator.CreateQrCode(data, QRCodeGenerator.ECCLevel.Q);
                var qrCode = new PngByteQRCode(qrCodeData);
                return qrCode.GetGraphic(20);
            }
            catch
            {
                return null;
            }
        }

        // URL completa del QR oficial de AFIP (RG 4892/2020) para un comprobante ya autorizado.
        public static string GenerarQrUrl(Entidades.FacturaElectronica factura, Entidades.Venta venta = null)
        {
            try
            {
                string payload = GenerarJSON(factura, venta);
                if (string.IsNullOrWhiteSpace(payload))
                    return "";

                return "https://www.afip.gob.ar/fe/qr/?p=" + payload;
            }
            catch
            {
                return "";
            }
        }

        private static string GenerarJSON(Entidades.FacturaElectronica factura, Entidades.Venta venta = null)
        {
            if (factura == null)
                return "";

            string fechaEmision = factura.FechaEmisionAfip?.ToString("yyyy-MM-dd");
            var empresaFactura = ObtenerEmpresaFactura(venta, factura);

            // El QR lleva el CUIT del titular que emitio el comprobante (el guardado en la factura).
            long cuitEmisor = ParseLongSeguro(ObtenerEmisorFactura(venta, factura, empresaFactura).Cuit.ToString());
            long nroCmp = ParseLongSeguro(factura.NroCbteAfip);
            long nroDocRec = ParseLongSeguro(factura.NroDocAfip);
            long codAut = ParseLongSeguro(factura.CAE1);
            int ptoVta = ParseIntSeguro(factura.PtoVtaAfip);

            if (cuitEmisor <= 0 || nroCmp <= 0 || codAut <= 0 || ptoVta <= 0)
                return "";

            // factura.TipoDocAfip guarda el codigo numerico de AFIP como string (ej. "80"=CUIT,
            // "96"=DNI, "99"=consumidor final/sin identificar).
            int tipoDocRec;
            if (!int.TryParse(factura.TipoDocAfip, out tipoDocRec) || tipoDocRec <= 0)
                tipoDocRec = 99;

            decimal importe = Convert.ToDecimal(factura.ImporteTotal);

            var qrData = new
            {
                ver = 1,
                fecha = fechaEmision,
                cuit = cuitEmisor,
                ptoVta,
                tipoCmp = factura.CodTipoCbteAfip,
                nroCmp,
                importe,
                moneda = "PES",
                ctz = 1,
                tipoDocRec,
                nroDocRec,
                tipoCodAut = "E",
                codAut
            };

            string jsonData = JsonSerializer.Serialize(qrData);
            return Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(jsonData));
        }

        // Emisor del comprobante: el guardado en la factura (titulares fiscales); sin el, los datos de la empresa.
        private static Entidades.EmisorFiscal ObtenerEmisorFactura(Entidades.Venta venta, Entidades.FacturaElectronica factura, Entidades.Empresa empresa)
        {
            var sucursal = venta != null && venta.Sucursal != null ? venta.Sucursal
                : (factura != null && factura.Venta != null ? factura.Venta.Sucursal : null);
            return Entidades.EmisorFiscal.DesdeFactura(factura, empresa, sucursal);
        }

        private static Entidades.Empresa ObtenerEmpresaFactura(Entidades.Venta venta, Entidades.FacturaElectronica factura)
        {
            return (venta != null && venta.Sucursal != null ? venta.Sucursal.Empresa : null)
                ?? (factura != null && factura.Venta != null && factura.Venta.Sucursal != null ? factura.Venta.Sucursal.Empresa : null);
        }

        private static string QuitarUltimoCaracterSiCorresponde(string texto)
        {
            if (string.IsNullOrWhiteSpace(texto))
                return "FACTURA";

            texto = texto.Trim();
            return texto.Length > 1 ? texto.Substring(0, texto.Length - 1) : texto;
        }

        private static string ObtenerObservacionesComprobante(Entidades.Venta venta, Entidades.FacturaElectronica factura)
        {
            if (factura != null)
                return factura.Observaciones ?? "";

            return venta != null ? (venta.Observaciones ?? "") : "";
        }

        private static long ParseLongSeguro(string texto)
        {
            if (string.IsNullOrWhiteSpace(texto))
                return 0;

            string soloDigitos = new string(texto.Where(char.IsDigit).ToArray());
            long valor;
            return long.TryParse(soloDigitos, out valor) ? valor : 0;
        }

        private static int ParseIntSeguro(string texto)
        {
            int valor;
            return int.TryParse(texto, out valor) ? valor : 0;
        }

        private static string ConvertirMontoEnTexto(Entidades.Venta venta, Entidades.FacturaElectronica factura)
        {
            float importeFloat = factura != null && factura.Id > 0 ? factura.ImporteTotal : venta.TotalImporte;
            decimal monto = Convert.ToDecimal(importeFloat);
            if (monto == 0)
                return "Cero";

            string[] unidades = { "", "uno", "dos", "tres", "cuatro", "cinco", "seis", "siete", "ocho", "nueve" };
            string[] decenas = { "", "diez", "veinte", "treinta", "cuarenta", "cincuenta", "sesenta", "setenta", "ochenta", "noventa" };
            string[] especiales = { "diez", "once", "doce", "trece", "catorce", "quince", "dieciséis", "diecisiete", "dieciocho", "diecinueve" };
            string[] centenas = { "", "cien", "doscientos", "trescientos", "cuatrocientos", "quinientos", "seiscientos", "setecientos", "ochocientos", "novecientos" };

            int millones = (int)(monto / 1000000);
            monto %= 1000000;
            int miles = (int)(monto / 1000);
            monto %= 1000;
            int cientos = (int)monto;
            monto -= cientos;

            int centavos = (int)((monto - Math.Truncate(monto)) * 100);

            string resultado = "Son pesos ";

            if (millones > 0)
                resultado += (millones > 1 ? ConvertirCentena(millones, unidades, decenas, especiales, centenas) + " millones " : "un millón ");

            if (miles > 0)
                resultado += (miles > 1 ? ConvertirCentena(miles, unidades, decenas, especiales, centenas) + " mil " : "mil ");

            if (cientos > 0)
                resultado += ConvertirCentena(cientos, unidades, decenas, especiales, centenas);

            if (centavos > 0)
                resultado += " con " + ConvertirCentena(centavos, unidades, decenas, especiales, centenas) + " centavos";

            return resultado.Trim();
        }

        private static string ConvertirCentena(int numero, string[] unidades, string[] decenas, string[] especiales, string[] centenas)
        {
            if (numero == 0) return "";

            string texto = "";

            if (numero > 99)
            {
                if (numero == 100)
                    return "cien";

                texto = centenas[numero / 100] + " ";
                numero %= 100;
            }

            if (numero > 19)
                texto += decenas[numero / 10] + (numero % 10 > 0 ? " y " + unidades[numero % 10] : "");
            else if (numero >= 10)
                texto += especiales[numero - 10];
            else if (numero > 0)
                texto += unidades[numero];

            return texto.Trim();
        }

        // Port de Web/Controllers/ProductosController.cs GenerarPdfEtiquetas/DibujarEtiqueta
        // (Modulo 3, etiquetas de producto) -- mismas proporciones/3 tamanos que el original
        // (iTextSharp, posicionamiento absoluto con ColumnText/PdfContentByte), reescrito
        // declarativo con QuestPDF: en vez de calcular filas/columnas por pagina y llamar
        // document.NewPage() a mano, se arma una fila de ancho fijo por cada "fila" de etiquetas
        // (ConstantItem, no Grid -- Grid de QuestPDF reparte el ancho disponible en columnas
        // relativas, lo que estiraria cada etiqueta mas alla de su tamano fisico real, rompiendo
        // la alineacion con la hoja de stickers pre-cortada) y se deja que QuestPDF autopagine
        // cuando el contenido no entra, mismo resultado visual con menos codigo manual.
        //
        // Codigo de barras (EAN-13/EAN-8/Code128, con el mismo digito verificador que valida el JS
        // de esta vista) via ZXing.Net + SVG -- QuestPDF no genera codigos de barra nativamente
        // (su propia documentacion recomienda ZXing.Net via SVG), y SVG evita System.Drawing
        // (mismo motivo que QRCoder/PngByteQRCode en el resto de este archivo).
        private sealed class TamanoEtiqueta
        {
            public float AnchoMm;
            public float AltoMm;
            public bool MostrarFecha;
            public float FuenteNombreGrande;
            public float FuenteNombreMedia;
            public float FuenteNombreChica;
            public float FuentePrecio;
            public float FuentePrecioLabel;
            public float FuenteFecha;
            // Bajada (mm) del "$" y de los centavos respecto del tope de la linea del precio, para que queden alineados
            // con lo alto de los enteros (el interlineado de la fuente grande deja aire arriba).
            public float OffsetSuperindiceMm;
        }

        private static TamanoEtiqueta ResolverTamanoEtiquetaInterno(string tamano)
        {
            switch ((tamano ?? "").Trim().ToLowerInvariant())
            {
                case "chica":
                    return new TamanoEtiqueta
                    {
                        AnchoMm = 40,
                        AltoMm = 30,
                        MostrarFecha = true,
                        FuenteNombreGrande = 7.4f,
                        FuenteNombreMedia = 5.9f,
                        FuenteNombreChica = 5.1f,
                        FuentePrecio = 22,
                        FuentePrecioLabel = 3.6f,
                        FuenteFecha = 2,
                        OffsetSuperindiceMm = 0.7f
                    };
                case "grande":
                    return new TamanoEtiqueta
                    {
                        AnchoMm = 100,
                        AltoMm = 50,
                        MostrarFecha = true,
                        FuenteNombreGrande = 15.5f,
                        FuenteNombreMedia = 12.5f,
                        FuenteNombreChica = 10.5f,
                        FuentePrecio = 46,
                        FuentePrecioLabel = 6.8f,
                        FuenteFecha = 5,
                        OffsetSuperindiceMm = 1.5f
                    };
                case "mediana":
                default:
                    return new TamanoEtiqueta
                    {
                        AnchoMm = 60,
                        AltoMm = 35,
                        MostrarFecha = true,
                        FuenteNombreGrande = 11f,
                        FuenteNombreMedia = 8.8f,
                        FuenteNombreChica = 7.6f,
                        FuentePrecio = 32,
                        FuentePrecioLabel = 4.6f,
                        FuenteFecha = 3,
                        OffsetSuperindiceMm = 1f
                    };
            }
        }

        // Las etiquetas ya no llevan logo (2026-10-22, pedido del usuario): este servicio sigue libre de acceso a disco/DI.
        public static byte[] GenerarPdfEtiquetas(List<Entidades.Corte> productos, string tamano)
        {
            return ConstruirDocumentoEtiquetas(productos, tamano).GeneratePdf();
        }

        // Se separa del PDF para poder revisar el diseno de la etiqueta como imagen (Document.GenerateImages) sin abrir el PDF.
        private static QuestPDF.Infrastructure.IDocument ConstruirDocumentoEtiquetas(List<Entidades.Corte> productos, string tamano)
        {
            var tam = ResolverTamanoEtiquetaInterno(tamano);
            string fechaImpresion = DateTime.Now.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
            float espacioMm = 2f;
            float margenMm = 10f;
            float anchoDisponibleMm = 210f - 2 * margenMm;
            int etiquetasPorFila = Math.Max(1, (int)((anchoDisponibleMm + espacioMm) / (tam.AnchoMm + espacioMm)));

            var documento = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(margenMm, Unit.Millimetre);

                    page.Content().Column(mainCol =>
                    {
                        mainCol.Spacing(espacioMm, Unit.Millimetre);

                        for (int i = 0; i < productos.Count; i += etiquetasPorFila)
                        {
                            var fila = productos.GetRange(i, Math.Min(etiquetasPorFila, productos.Count - i));

                            mainCol.Item().Row(row =>
                            {
                                row.Spacing(espacioMm, Unit.Millimetre);

                                foreach (var producto in fila)
                                {
                                    // ShowEntire: cada etiqueta es un bloque fisico fijo (60x35mm,
                                    // etc.) que tiene que quedar completo en una sola pagina -- sin
                                    // esto, QuestPDF puede partir el contenido de una etiqueta a la
                                    // mitad entre 2 paginas cuando no entra el resto de la fila
                                    // (bug real encontrado al verificar con datos reales: 2
                                    // productos generaban 2 paginas, nombre/precio en una y
                                    // codigo de barras/fecha en la otra).
                                    row.ConstantItem(tam.AnchoMm, Unit.Millimetre)
                                        .ShowEntire()
                                        .Height(tam.AltoMm, Unit.Millimetre)
                                        .Element(c => DibujarEtiqueta(c, producto, tam, fechaImpresion));
                                }
                            });
                        }
                    });
                });
            });

            return documento;
        }

        // Diseno "A" (2026-10-22, pedido del usuario): nombre en negrita (hasta 2 lineas) sobre una linea, precio grande
        // a la derecha con "$" y centavos chicos arriba (formato argentino: 9.900 + 00), y abajo el codigo de barras a la
        // izquierda con la unidad ("PRECIO POR KG"/"POR UNIDAD", etiqueta oscura) y la fecha de emision a la derecha.
        // Sin logo. Todos los tamanos usan las mismas proporciones; cambian solo las fuentes (ver ResolverTamanoEtiquetaInterno).
        private static void DibujarEtiqueta(IContainer container, Entidades.Corte producto, TamanoEtiqueta tam, string fechaImpresion)
        {
            float padMm = tam.AnchoMm * 0.05f;
            string nombre = (producto.CorteDesc ?? "").ToUpperInvariant();

            // Nombre corto: una linea grande. Mediano: hasta 2 lineas. Muy largo: 2 lineas con la fuente chica (ClampLines corta el resto).
            float fuenteNombre = nombre.Length > 60 ? tam.FuenteNombreChica : (nombre.Length > 22 ? tam.FuenteNombreMedia : tam.FuenteNombreGrande);

            // Precio en formato argentino: miles con punto y centavos aparte ("9.900" + "00"). Se arma a mano (no con
            // la cultura es-AR) para no depender de los datos de cultura del servidor.
            decimal precio = Math.Round((decimal)producto.PrecioKg, 2, MidpointRounding.AwayFromZero);
            long entero = (long)Math.Truncate(precio);
            string textoEntero = entero.ToString("#,0", CultureInfo.InvariantCulture).Replace(',', '.');
            string textoCentavos = ((int)Math.Round((precio - entero) * 100, MidpointRounding.AwayFromZero)).ToString("00", CultureInfo.InvariantCulture);

            float fuenteSimbolo = tam.FuentePrecio * 0.38f;
            float fuenteCentavos = tam.FuentePrecio * 0.43f;

            container
                .Border(0.4f)
                .BorderColor(Colors.Grey.Lighten1)
                // Padding mayormente horizontal (el vertical es una fraccion): con bandas verticales que ocupan casi
                // todo el alto, un padding parejo tiraba DocumentLayoutException bajo ShowEntire() con datos reales.
                .PaddingHorizontal(padMm, Unit.Millimetre)
                .PaddingVertical(padMm * 0.3f, Unit.Millimetre)
                .Column(col =>
                {
                    // --- Nombre: alto fijo para que el precio quede siempre a la misma altura (1 o 2 lineas) ---
                    // LineHeight(1): QuestPDF reserva interlineado extra por defecto; sin achicarlo cada linea pesa mas.
                    col.Item().Height(tam.AltoMm * 0.27f, Unit.Millimetre).AlignMiddle()
                        .Text(texto =>
                        {
                            texto.DefaultTextStyle(s => s.FontSize(fuenteNombre).Bold().LineHeight(1.05f));
                            texto.ClampLines(2);
                            texto.Span(nombre);
                        });

                    // --- Linea divisoria ---
                    col.Item().PaddingVertical(0.2f, Unit.Millimetre).LineHorizontal(0.75f).LineColor(Colors.Grey.Darken2);

                    // --- Precio: "$" y centavos alineados arriba, enteros grandes ---
                    col.Item().Row(row =>
                    {
                        row.RelativeItem();
                        row.AutoItem().AlignTop().PaddingTop(tam.OffsetSuperindiceMm * 1f, Unit.Millimetre)
                            .Text("$").FontSize(fuenteSimbolo).Bold().LineHeight(1f);
                        row.AutoItem().PaddingHorizontal(0.3f, Unit.Millimetre)
                            .Text(textoEntero).FontSize(tam.FuentePrecio).Bold().LineHeight(1f);
                        row.AutoItem().AlignTop().PaddingTop(tam.OffsetSuperindiceMm, Unit.Millimetre)
                            .Text(textoCentavos).FontSize(fuenteCentavos).Bold().LineHeight(1f);
                    });

                    // --- Pie: codigo de barras (izquierda) | unidad y fecha de emision (derecha) ---
                    // Alto del codigo acotado explicitamente: sin limite, el SVG puede pedir mas espacio del pensado.
                    col.Item().Row(row =>
                    {
                        string svg = GenerarBarcodeSvg(producto.Codigo);
                        if (svg != null)
                        {
                            // Se quita el texto que dibuja ZXing dentro del SVG (sale diminuto) y se escribe el numero aparte,
                            // con una fuente legible, justo debajo de las barras.
                            string svgBarras = System.Text.RegularExpressions.Regex.Replace(
                                svg, "<text[^>]*>.*?</text>", "", System.Text.RegularExpressions.RegexOptions.Singleline);

                            row.ConstantItem(tam.AnchoMm * 0.5f, Unit.Millimetre).Column(izquierda =>
                            {
                                izquierda.Item().Height(tam.AltoMm * 0.27f, Unit.Millimetre).AlignLeft().AlignTop().Svg(svgBarras).FitArea();
                                izquierda.Item().PaddingLeft(0.5f, Unit.Millimetre).Text(producto.Codigo.ToString(CultureInfo.InvariantCulture))
                                    .FontSize(tam.FuentePrecioLabel).FontColor(Colors.Grey.Darken3).LineHeight(1f);
                            });
                        }
                        else
                        {
                            row.ConstantItem(tam.AnchoMm * 0.5f, Unit.Millimetre).AlignLeft().AlignMiddle()
                                .Text("Cód: " + producto.Codigo).FontSize(tam.FuentePrecioLabel + 1).LineHeight(1f);
                        }

                        row.RelativeItem().ExtendVertical().Column(derecha =>
                        {
                            derecha.Item().AlignRight().CornerRadius(1.2f, Unit.Millimetre).Background(Colors.Grey.Darken4)
                                .PaddingHorizontal(1.3f, Unit.Millimetre).PaddingVertical(0.35f, Unit.Millimetre)
                                .Text(producto.Pesable ? "PRECIO POR KG" : "PRECIO POR UNIDAD")
                                .FontSize(tam.FuentePrecioLabel).Bold().FontColor(Colors.White).LineHeight(1f);

                            // ExtendVertical + AlignBottom empuja la fecha al borde inferior de la etiqueta (mismo
                            // mecanismo que el pie de los comprobantes de este archivo).
                            if (tam.MostrarFecha)
                            {
                                derecha.Item().ExtendVertical().AlignBottom().AlignRight().Text(text =>
                                {
                                    text.DefaultTextStyle(s => s.FontSize(tam.FuenteFecha).FontColor(Colors.Grey.Darken3).LineHeight(1f));
                                    text.Span("FECHA DE EMISIÓN ").Bold();
                                    text.Span(fechaImpresion);
                                });
                            }
                        });
                    });
                });
        }

        // Codifica producto.Codigo como EAN-13/EAN-8 cuando el digito verificador da valido
        // (mismo criterio que isValidEAN13/isValidEAN8 del JS de Productos/Index.cshtml -- una
        // sola definicion de "EAN valido" en todo el proyecto), con padding de ceros a la
        // izquierda porque Codigo se guarda como long y pierde el cero inicial de un EAN real. Si
        // no valida como EAN, cae a Code128 (cualquier largo numerico) -- sigue siendo escaneable,
        // igual que el original.
        private static string GenerarBarcodeSvg(long codigo)
        {
            try
            {
                string digitos = codigo.ToString(CultureInfo.InvariantCulture);
                string ean13 = digitos.PadLeft(13, '0');
                string ean8 = digitos.PadLeft(8, '0');

                ZXing.BarcodeFormat formato;
                string valor;

                if (digitos.Length <= 13 && EsEan13Valido(ean13))
                {
                    formato = ZXing.BarcodeFormat.EAN_13;
                    valor = ean13;
                }
                else if (digitos.Length <= 8 && EsEan8Valido(ean8))
                {
                    formato = ZXing.BarcodeFormat.EAN_8;
                    valor = ean8;
                }
                else
                {
                    formato = ZXing.BarcodeFormat.CODE_128;
                    valor = digitos;
                }

                var writer = new ZXing.MultiFormatWriter();
                var matriz = writer.encode(valor, formato, 300, 100);
                var renderer = new ZXing.Rendering.SvgRenderer();
                return renderer.Render(matriz, formato, valor).Content;
            }
            catch
            {
                return null;
            }
        }

        private static bool EsEan13Valido(string code13)
        {
            if (code13 == null || code13.Length != 13 || !code13.All(char.IsDigit))
                return false;

            int suma = 0;
            for (int i = 0; i < 12; i++)
            {
                int digito = code13[i] - '0';
                suma += (i % 2 == 0) ? digito : digito * 3;
            }
            int check = (10 - (suma % 10)) % 10;
            return check == (code13[12] - '0');
        }

        private static bool EsEan8Valido(string code8)
        {
            if (code8 == null || code8.Length != 8 || !code8.All(char.IsDigit))
                return false;

            int suma = 0;
            for (int i = 0; i < 7; i++)
            {
                int digito = code8[i] - '0';
                suma += (i % 2 == 0) ? digito * 3 : digito;
            }
            int check = (10 - (suma % 10)) % 10;
            return check == (code8[7] - '0');
        }

        // Port de MovimientosController.GenerarPdfMovimiento (iTextSharp) a QuestPDF -- mismo
        // contenido/orden (cabecera + tabla de lineas + totales), Modulo Movimientos.
        public static byte[] GenerarPdfMovimiento(Entidades.Movimiento movimiento, List<Entidades.CortePorMovimiento> lineas)
        {
            var culturaInv = CultureInfo.InvariantCulture;
            var documento = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(24, Unit.Point);
                    page.DefaultTextStyle(x => x.FontSize(10));

                    page.Content().Column(col =>
                    {
                        col.Spacing(4);

                        col.Item().Text("Movimiento").FontSize(16).Bold();
                        col.Item().Text("ID: " + movimiento.IdMovimiento);
                        col.Item().Text("Origen: " + (movimiento.SucursalOrigen != null ? movimiento.SucursalOrigen.SucursalNombre : "-"));
                        col.Item().Text("Destino: " + (movimiento.SucursalDestino != null ? movimiento.SucursalDestino.SucursalNombre : "-"));
                        col.Item().Text("Fecha: " + movimiento.FechaMovimiento.ToString("dd/MM/yyyy HH:mm"));

                        if (!string.IsNullOrWhiteSpace(movimiento.Observaciones))
                            col.Item().Text("Observaciones: " + movimiento.Observaciones);

                        col.Item().PaddingTop(6).Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                c.RelativeColumn(2.5f);
                                c.RelativeColumn(6f);
                                c.RelativeColumn(2f);
                                c.RelativeColumn(2f);
                            });

                            table.Header(h =>
                            {
                                h.Cell().Text("Código").Bold();
                                h.Cell().Text("Producto").Bold();
                                h.Cell().Text("Cant. Un.").Bold();
                                h.Cell().Text("Kgs.").Bold();
                            });

                            foreach (var linea in lineas)
                            {
                                table.Cell().Text(linea.Corte != null ? linea.Corte.Codigo.ToString() : "");
                                table.Cell().Text(linea.Corte != null ? linea.Corte.CorteDesc : "");
                                table.Cell().Text(linea.CantUnidad.ToString());
                                table.Cell().Text(linea.CantKg.ToString("F3", culturaInv));
                            }
                        });

                        col.Item().PaddingTop(6).Text("Total unidades: " + lineas.Sum(x => x.CantUnidad)).Bold();
                        col.Item().Text("Total kilos: " + lineas.Sum(x => x.CantKg).ToString("F3", culturaInv)).Bold();
                    });
                });
            });

            return documento.GeneratePdf();
        }

        // PDF de Ventas > Lineas (2026-10-13, ver docs/DECISIONS.md "Exportar Lineas de venta a PDF y Excel").
        // Mismo corte por venta que la pantalla: una banda con fecha + Venta ID + total, una linea gris con los
        // datos de la venta (cliente, vendedor, forma de pago...) y la tabla de sus lineas. Cierra con los
        // mismos totales que las tarjetas de la pantalla. Textos y formatos: LineasVentaExportHelper (compartido
        // con el Excel, GenerarExcelCore). Limite conocido: sin tope de filas, igual que la pantalla (que no pagina).
        public static byte[] GenerarPdfLineasVenta(WebCore.Models.VentaLineasIndexVm model, string sucursalNombre, LineasExportTextos? textos = null)
        {
            // textos distintos de Ventas (p. ej. Expendios generados, 2026-10-29) reutilizan este mismo PDF.
            textos ??= LineasExportTextos.Ventas;
            string filtros = textos.Filtros ?? LineasVentaExportHelper.Filtros(model);
            var totales = LineasVentaExportHelper.Totales(model);

            var documento = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(24, Unit.Point);
                    page.DefaultTextStyle(x => x.FontSize(9));

                    page.Content().Column(col =>
                    {
                        col.Spacing(8);

                        // Encabezado del reporte: titulo, periodo/sucursal y filtros activos (si hay).
                        col.Item().Column(cabecera =>
                        {
                            cabecera.Spacing(2);
                            cabecera.Item().Text(textos.Titulo).FontSize(16).Bold();
                            cabecera.Item().Text(LineasVentaExportHelper.Periodo(model, sucursalNombre)).FontColor(Colors.Grey.Darken2);
                            if (filtros.Length > 0)
                                cabecera.Item().Text(filtros).FontColor(Colors.Grey.Darken2);
                        });

                        if (model.Ventas.Count == 0)
                            col.Item().Text(textos.MensajeSinRegistros).Italic().FontColor(Colors.Grey.Darken1);

                        // Una tabla por venta (el "corte" de la pantalla). Se asume al menos una linea por venta:
                        // ConstruirModeloLineas omite las ventas sin lineas.
                        foreach (var venta in model.Ventas)
                        {
                            col.Item().Table(tabla =>
                            {
                                tabla.ColumnsDefinition(c =>
                                {
                                    c.RelativeColumn(2.6f);
                                    c.RelativeColumn(5.0f);
                                    c.RelativeColumn(2.2f);
                                    c.RelativeColumn(1.8f);
                                    c.RelativeColumn(2.2f);
                                    c.RelativeColumn(2.6f);
                                });

                                // La banda de la venta y sus datos van DENTRO del encabezado de la tabla (no como elementos
                                // sueltos encima): asi (1) la banda no puede quedar sola al pie de una hoja, separada de sus
                                // lineas (si no entra el encabezado con al menos una linea, la tabla pasa entera a la hoja
                                // siguiente; EnsureSpace no sirve para esto) y (2) si la venta sigue en otra hoja, el encabezado
                                // se repite con la banda y se sabe a que venta pertenecen las filas.
                                tabla.Header(h =>
                                {
                                    // Banda: fecha y Venta ID a la izquierda, total (de toda la venta) a la derecha.
                                    h.Cell().ColumnSpan(6).Background("#F0F0F0").Padding(5).Row(fila =>
                                    {
                                        fila.RelativeItem().Column(izquierda =>
                                        {
                                            izquierda.Item().Text(venta.ResumenCompacto ?? "").Bold().FontSize(10);
                                            izquierda.Item().Text(venta.ResumenSecundario ?? "").FontColor(Colors.Grey.Darken1);
                                        });

                                        fila.AutoItem().AlignMiddle().Background(Colors.Green.Darken2)
                                            .PaddingVertical(2).PaddingHorizontal(8)
                                            .Text(LineasVentaExportHelper.Moneda(venta.TotalImporte)).FontColor(Colors.White).Bold();
                                    });

                                    // Datos de la venta (los que la pantalla oculta tras "Ver detalles").
                                    h.Cell().ColumnSpan(6).PaddingHorizontal(5).PaddingVertical(2)
                                        .Text(LineasVentaExportHelper.DatosVenta(venta, textos.EtiquetasDatos)).FontSize(8).FontColor(Colors.Grey.Darken2);

                                    // Titulos de columna (las 4 ultimas son numericas: alineadas a la derecha).
                                    string[] titulos = LineasVentaExportHelper.EncabezadosColumnas;
                                    for (int i = 0; i < titulos.Length; i++)
                                    {
                                        var celda = h.Cell().Background("#E9ECEF").Padding(3);
                                        if (i >= 2)
                                            celda = celda.AlignRight();
                                        celda.Text(titulos[i]).Bold().FontSize(8);
                                    }
                                });

                                foreach (var linea in venta.Lineas)
                                {
                                    tabla.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(3).Text(linea.Codigo ?? "");
                                    tabla.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(3).Text(linea.Producto ?? "");
                                    tabla.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(3).AlignRight().Text(LineasVentaExportHelper.Kg(linea.CantidadKg));
                                    tabla.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(3).AlignRight().Text(LineasVentaExportHelper.TaraKg(linea.TaraKg));
                                    tabla.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(3).AlignRight().Text(LineasVentaExportHelper.Importe(linea.Precio));
                                    tabla.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(3).AlignRight().Text(LineasVentaExportHelper.Importe(linea.Total));
                                }
                            });
                        }

                        // Totales generales (mismos que las tarjetas de la pantalla). ShowEntire: bloque chico que no debe
                        // partirse entre dos hojas (Total Kg arriba y la cantidad de lineas en la siguiente).
                        if (model.Ventas.Count > 0)
                        {
                            col.Item().ShowEntire().Background("#E9ECEF").Padding(6).Column(resumen =>
                            {
                                resumen.Spacing(2);
                                resumen.Item().Row(fila =>
                                {
                                    fila.RelativeItem().Text(texto =>
                                    {
                                        texto.Span("Total Kg: ").Bold();
                                        texto.Span(LineasVentaExportHelper.Kg(totales.TotalKg));
                                    });
                                    fila.RelativeItem().AlignRight().Text(texto =>
                                    {
                                        texto.Span("Total pesos: ").Bold();
                                        texto.Span(LineasVentaExportHelper.Moneda(totales.TotalPesos));
                                    });
                                });
                                resumen.Item().Text(LineasVentaExportHelper.ResumenCantidades(totales.CantidadLineas, totales.CantidadRegistros))
                                    .FontColor(Colors.Grey.Darken2);
                            });
                        }
                    });

                    page.Footer().AlignCenter().Text(texto =>
                    {
                        texto.DefaultTextStyle(x => x.FontSize(8).FontColor(Colors.Grey.Darken1));
                        texto.Span("Página ");
                        texto.CurrentPageNumber();
                        texto.Span(" de ");
                        texto.TotalPages();
                    });
                });
            });

            return documento.GeneratePdf();
        }
    }
}
