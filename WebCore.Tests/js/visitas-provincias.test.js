// Lista IP -> provincia de "Visitas y publicidad" (Scripts/visitas/preparar-provincias.js), con un CSV chico inventado.
const test = require('node:test'), assert = require('node:assert'), fs = require('fs'), os = require('os'), path = require('path');
const { preparar, lugar } = require('../../Scripts/visitas/preparar-provincias.js');

async function conCsv(texto) {
    const carpeta = fs.mkdtempSync(path.join(os.tmpdir(), 'provincias-'));
    try {
        fs.writeFileSync(path.join(carpeta, 'e.csv'), texto);
        const resultado = await preparar(path.join(carpeta, 'e.csv'), path.join(carpeta, 's.sql'));
        return { ...resultado, filas: fs.readFileSync(path.join(carpeta, 's.sql'), 'utf8').split('\n').filter(f => f.includes('\t')) };
    } finally { fs.rmSync(carpeta, { recursive: true }); }
}

test('junta los rangos seguidos del mismo lugar y deja afuera los que no dicen', async () => {
    const r = await conCsv([
        '1.0.0.0,1.0.0.255,OC,AU,Queensland,"South, Brisbane",-27,153', '1.0.1.0,1.0.1.255,AS,CN,Fujian,Fuzhou,26,119',
        '1.0.2.0,1.0.2.255,SA,AR,Santa Fe,Rosario,-32,-60', '1.0.3.0,1.0.3.255,SA,AR,Santa Fe,San Lorenzo,-32,-60',
        '1.0.4.0,1.0.4.255,ZZ,ZZ,,,0,0', '1.0.5.0,1.0.5.255,SA,AR,Marte,X,0,0', '2800::,2800::ffff,SA,AR,Cordoba,Cordoba,0,0'].join('\n'));
    assert.deepStrictEqual(r.filas, ['1.0.0.0\t1.0.1.255\tOtro país', '1.0.2.0\t1.0.3.255\tSanta Fe', '2800::\t2800::ffff\tCórdoba']);
    assert.deepStrictEqual(r.sinReconocer, [['Marte', 1]]);
});

test('nombres de provincia escritos de otra forma', () => {
    assert.equal(lugar('AR', 'Buenos Aires F.D.'), 'Ciudad de Buenos Aires');
    assert.equal(lugar('AR', 'Provincia de Buenos Aires'), 'Buenos Aires');
    assert.equal(lugar('AR', 'Tucuman'), 'Tucumán');
    assert.equal(lugar('AR', 'Tierra del Fuego, Antártida e Islas del Atlántico Sur'), 'Tierra del Fuego');
    assert.equal(lugar('UY', 'Rio Negro'), 'Otro país');
});

test('un archivo con otras columnas corta con error', async () => {
    await assert.rejects(conCsv('ip,lugar\n1.0.0.0,x'), /inesperado/);
});
