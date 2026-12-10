using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Entidades
{
    public class CortePorEmbutido
    {
        private int idCorteEmbutido;
        public float kgUtilizado;
         public Embutido embutido;
         public Corte corte;
         private bool pesoBalanza;

         public int IdCorteEmbutido
         {
             get { return idCorteEmbutido; }
             set { idCorteEmbutido = value; }
         }

         public bool PesoBalanza
         {
             get { return pesoBalanza; }
             set { pesoBalanza = value; }
         }

        // Tara de balanza con que se peso la linea (docs/DECISIONS.md "Taras de balanza"); null = sin tara o no pesada.
        public decimal? TaraKg { get; set; }

        public float KgUtilizado
        {
            get
            {
                return kgUtilizado;
            }
            set
            {
                kgUtilizado = value;
            }
        }

        public Embutido Embutido
        {
            get
            {
                return embutido;
            }
            set
            {
                embutido = value;
            }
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
    }
}
