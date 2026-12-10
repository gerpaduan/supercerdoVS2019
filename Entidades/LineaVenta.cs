using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Entidades
{
    public class LineaVenta
    {
        public enum estados
        {
            NoAnulado = 0,
            Anulado = 1,
        }

        public static int getIdEstado(estados estadoParam)
        {
            return Convert.ToInt32(estadoParam);
        }

        public static bool esAnulado(int estadoLineaVenta)
        {
            return estadoLineaVenta.Equals(Convert.ToInt32(estados.Anulado));
        }

        int idLineaVenta;
         float cantKg;
         float precioKg;
         float precioKgOriginal;
        float bonificacion;
         float precioReal;
        private float idAlicuotaIva;
        float alicuotaIva;
         Corte corte;
         Venta venta;
         int estado;
         int indexAnulado = -1;
         private bool pesoBalanza;
         int random;
        //Variables de redondeo y ajuste por tarjeta   
         float kgsAjusteTarj;
         float kgsRedondeo;
         float kgsTotalCalculado;
         float ajustePrecio;
        int idExpendio= 0;

         public float AjustePrecio
         {
             get { return AjustePrecio1; }
             set { AjustePrecio1 = value; }
         }

         public float KgsTotalCalculado
         {
             get { return kgsTotalCalculado; }
             set { kgsTotalCalculado = value; }
         }

         public float KgsRedondeo
         {
             get { return kgsRedondeo; }
             set { kgsRedondeo = value; }
         }

         public float KgsAjusteTarj
         {
             get { return kgsAjusteTarj; }
             set { kgsAjusteTarj = value; }
         }

         public int Random
         {
             get { return random; }
             set { random = value; }
         }

         public int IdLineaVenta
         {
             get { return idLineaVenta; }
             set { idLineaVenta = value; }
         }

         // Tara que tenia la balanza al pesar la linea en el POS de WebCore (2026-12-09, docs/DECISIONS.md "Taras de balanza").
         // null = sin tara, tipeada, de etiqueta o linea anterior al cambio. Tambien se usa para las lineas de expendio.
         public decimal? TaraKg { get; set; }

         public bool PesoBalanza
         {
             get { return pesoBalanza; }
             set { pesoBalanza = value; }
         }

         public int IndexAnulado
         {
             get { return indexAnulado; }
             set { indexAnulado = value; }
         }

        public float CantKg
        {
            get
            {
                return cantKg;
            }
            set
            {
                cantKg = value;
            }
        }

        public float PrecioKg
        {
            get
            {
                return precioKg;
            }
            set
            {
                precioKg = value;
            }
        }

        public float Bonificacion
        {
            get { return bonificacion; }
            set { bonificacion = value; }
        }

        public float PrecioReal
        {
            get { return precioReal; }
            set { precioReal = value; }
        }

        public Corte Corte
        {
            get
            {
                return corte;
            }
            set
            {
                corte = value;
            }
        }

        public Venta Venta
        {
            get
            {
                return venta;
            }
            set
            {
                venta = value;
            }
        }

        public int Estado
        {
            get
            {
                return estado;
            }
            set
            {
                estado = value;
            }
        }


        public int Codigo { get ; set ; }
        public float AlicuotaIva { get => alicuotaIva; set => alicuotaIva = value; }
        public float IdAlicuotaIva { get => idAlicuotaIva; set => idAlicuotaIva = value; }
        public float AjustePrecio1 { get => ajustePrecio; set => ajustePrecio = value; }
        public int IdExpendio { get => idExpendio; set => idExpendio = value; }
        public float PrecioKgOriginal { get => precioKgOriginal; set => precioKgOriginal = value; }

        public float ImporteConIva()
        {
            return (float)Math.Round(CantKg * PrecioKg, 2);
        }

        public float ImporteNeto()
        {
            float total = ImporteConIva();
            return (float)Math.Round(total / (1 + AlicuotaIva / 100f), 2);
        }

        public float ImporteIva()
        {
            return (float)Math.Round(ImporteConIva() - ImporteNeto(), 2);
        }
    }
}
