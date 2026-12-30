using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Entidades
{
    public class Sucursal
    {
        public int idSucursal;
        public string sucursal;

        // Nuevos campos
        public int IdEmpresa { get; set; }
        public int CodPuntoVentaAfip { get; set; }
        public string Direccion { get; set; }
        public string Localidad { get; set; }
        public string Provincia { get; set; }
        public string Pais { get; set; }
        public decimal? Latitud { get; set; }
        public decimal? Longitud { get; set; }
        public int RadioLoginMetros { get; set; }
        public bool ValidarUbicacionLogin { get; set; }
        public DateTime? Creado { get; set; }
        public string Observaciones { get; set; }

        // Color de la etiqueta (codigo de ColorSucursal); null = sin color. ColorDisponible es false si a la base todavia le falta la columna.
        public string Color { get; set; }
        public bool ColorDisponible { get; set; }

        public Entidades.Empresa Empresa { get; set; }

        public int IdSucursal
        {
            get
            {
                return idSucursal;
            }
            set
            {
                idSucursal = value;
            }
        }

        public string SucursalNombre
        {
            get
            {
                return sucursal;
            }
            set
            {
                sucursal = value;
            }
        }

        public int getPtoVtaAfip(int idSucursal)
        {
            int nroPtoVtaAfip = 0;
            switch (idSucursal)
            {
                case 1:
                    nroPtoVtaAfip = 7;
                    break;
                case 2: 
                    nroPtoVtaAfip = 6;
                    break;
                default:
                    break;
            }
            return nroPtoVtaAfip;
        }

        public string getNomSucPorPtoVtaAfip(int ptoVtaAfip)
        {
            string nomSucursal = "No Encontrada";
            switch (ptoVtaAfip)
            {
                case 6:
                    nomSucursal = "San Martin";
                    break;
                case 7:
                    nomSucursal = "San Lorenzo";
                    break;
                default:
                    break;
            }
            return nomSucursal;
        }
    }
}
