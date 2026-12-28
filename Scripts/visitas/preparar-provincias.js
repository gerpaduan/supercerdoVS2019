// Arma la lista IP -> provincia de "Visitas y publicidad" a partir del CSV gratuito DB-IP City Lite (https://db-ip.com, CC BY 4.0).
// De los millones de rangos del mundo deja los de Argentina con su provincia y junta todo el resto como "Otro pais".
//
// Uso: node Scripts/visitas/preparar-provincias.js <dbip-city-lite-AAAA-MM.csv[.gz]> <salida.sql>
// Despues: psql ... -v ON_ERROR_STOP=1 -f <salida.sql>  (rol carnisys_admin). Reemplaza la lista entera en una sola transaccion.
// Columnas del CSV: desde, hasta, continente, pais, provincia, ciudad, latitud, longitud. Si cambian, corta con error.
'use strict';
const fs = require('fs'), zlib = require('zlib'), readline = require('readline'), net = require('net');

const OTRO_PAIS = 'Otro país';
const PROVINCIAS = ['Buenos Aires', 'Ciudad de Buenos Aires', 'Catamarca', 'Chaco', 'Chubut', 'Córdoba', 'Corrientes', 'Entre Ríos', 'Formosa',
    'Jujuy', 'La Pampa', 'La Rioja', 'Mendoza', 'Misiones', 'Neuquén', 'Río Negro', 'Salta', 'San Juan', 'San Luis', 'Santa Cruz', 'Santa Fe',
    'Santiago del Estero', 'Tierra del Fuego', 'Tucumán'];

const clave = t => t.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase().replace(/[^a-z ]/g, '').trim();
const porClave = new Map(PROVINCIAS.map(p => [clave(p), p]));
['buenos aires fd', 'ciudad autonoma de buenos aires', 'autonomous city of buenos aires', 'distrito federal', 'buenos aires city', 'caba']
    .forEach(c => porClave.set(c, 'Ciudad de Buenos Aires'));

// null: es de Argentina pero no dice (o no se reconoce) la provincia; queda "Sin datos".
function lugar(pais, provincia) {
    if (pais === 'ZZ' || pais === '') return null;
    if (pais !== 'AR') return OTRO_PAIS;
    const c = clave(provincia).replace(/^provincia (de |del )?/, '').replace(/ province$/, '');
    return porClave.get(c) || (c.startsWith('tierra del fuego') ? 'Tierra del Fuego' : null);
}

// Renglon de CSV con comillas opcionales.
function columnas(renglon) {
    const salida = []; let campo = '', dentro = false;
    for (let i = 0; i < renglon.length; i++) {
        const c = renglon[i];
        if (dentro) { if (c === '"') { if (renglon[i + 1] === '"') { campo += '"'; i++; } else dentro = false; } else campo += c; }
        else if (c === '"') dentro = true;
        else if (c === ',') { salida.push(campo); campo = ''; }
        else campo += c;
    }
    salida.push(campo);
    return salida;
}

async function preparar(entrada, salida) {
    let origen = fs.createReadStream(entrada);
    if (entrada.endsWith('.gz')) origen = origen.pipe(zlib.createGunzip());
    const destino = fs.createWriteStream(salida, 'utf8');
    destino.write("SET client_encoding = 'UTF8';\nBEGIN;\nDELETE FROM ipprovincia;\nCOPY ipprovincia (desde, hasta, lugar) FROM stdin;\n");

    let abierto = null, rangos = 0, leidos = 0;
    const sinReconocer = new Map();
    const cerrar = () => { if (abierto) { destino.write(`${abierto.desde}\t${abierto.hasta}\t${abierto.lugar}\n`); rangos++; } abierto = null; };

    for await (const renglon of readline.createInterface({ input: origen, crlfDelay: Infinity })) {
        if (!renglon) continue;
        const c = columnas(renglon);
        leidos++;
        const version = net.isIP(c[0]);
        if (c.length < 6 || !version || net.isIP(c[1]) !== version || !/^[A-Z]{2}$|^$/.test(c[3])) throw new Error(`Renglon ${leidos} inesperado: ${renglon.slice(0, 200)}`);
        const nombre = lugar(c[3], c[4]);
        if (nombre === null && c[3] === 'AR') sinReconocer.set(c[4], (sinReconocer.get(c[4]) || 0) + 1);
        // Vienen ordenados y sin huecos: los seguidos del mismo lugar son un solo rango.
        if (abierto && abierto.lugar === nombre && abierto.version === version) { abierto.hasta = c[1]; continue; }
        cerrar();
        if (nombre !== null) abierto = { desde: c[0], hasta: c[1], lugar: nombre, version };
    }
    cerrar();
    destino.end('\\.\nCOMMIT;\nANALYZE ipprovincia;\n');
    await new Promise((ok, mal) => { destino.on('finish', ok); destino.on('error', mal); });
    return { leidos, rangos, sinReconocer: [...sinReconocer] };
}

module.exports = { preparar, lugar, columnas };

if (require.main === module) {
    const [entrada, salida] = process.argv.slice(2);
    if (!entrada || !salida) { console.error('Uso: node preparar-provincias.js <entrada.csv[.gz]> <salida.sql>'); process.exit(1); }
    preparar(entrada, salida).then(r => {
        console.log(`${r.leidos} rangos leidos, ${r.rangos} guardados en ${salida}`);
        if (r.sinReconocer.length) console.log('Provincias de Argentina sin reconocer (quedan "Sin datos"):', r.sinReconocer);
    }).catch(e => { console.error(e.message); process.exit(1); });
}
