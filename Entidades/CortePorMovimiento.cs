using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Entidades
{
    public class CortePorMovimiento
    {
        private int idCorteMovimiento;
        private Movimiento movimiento;
        private Corte corte;
        private float cantKg;
        private bool permitirIngreso;
        private DateTime? creado;

        // Momento en que el operador agrego la linea al movimiento (cortepormovimiento.creado). El inicio del movimiento es la
        // hora de su primera linea. Null en las lineas anteriores a la columna y en SQL Server (todavia sin esa columna).
        public DateTime? Creado
        {
            get { return creado; }
            set { creado = value; }
        }

        public bool PermitirIngreso
        {
            get { return permitirIngreso; }
            set { permitirIngreso = value; }
        }

        // Tara de balanza con que se peso la linea (docs/DECISIONS.md "Taras de balanza"); null = sin tara o no pesada.
        public decimal? TaraKg { get; set; }

        private int cantUnidad;

        public int CantUnidad
        {
            get { return cantUnidad; }
            set { cantUnidad = value; }
        }
        private bool pesoBalanza;

        public bool PesoBalanza
        {
            get { return pesoBalanza; }
            set { pesoBalanza = value; }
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

        public Movimiento Movimientos
        {
            get
            {
                return movimiento;
            }
            set
            {
                movimiento = value;
            }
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

        public int IdCorteMovimiento
        {
            get
            {
                return idCorteMovimiento;
            }
            set
            {
                idCorteMovimiento = value;
            }
        }
    }
}
