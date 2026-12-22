-- Datos ficticios para el video "formula" (Escenarios/Formula.cs). SOLO base de DESARROLLO (Postgres local), rol admin.
-- El usuario de prueba 9101 se crea aparte (lleva clave). Se borra todo con formula-limpieza.sql.
-- El elaborado "Chorizo puro cerdo" (codigo 9914) NO se crea aca: se da de alta en camara.
BEGIN;
SELECT set_config('app.id_empresa', '1', true);
DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM corte WHERE idcorte BETWEEN 9000011 AND 9000019 OR (idempresa = 1 AND codigo BETWEEN 9911 AND 9917))
     OR EXISTS (SELECT 1 FROM personas WHERE idpersona = 9000002) OR EXISTS (SELECT 1 FROM compras WHERE idcompra = 9000011) THEN
    RAISE EXCEPTION 'ya hay datos de ejemplo: limpiar antes';
  END IF;
END $$;
INSERT INTO personas (idpersona, identificacion, razonsocial, idiva, cuit, telefono, email, domicilio, ciudad, tipo, ctacte,
                      bonificacion, marca, idempresa, creado, ctactereservada)
VALUES (9000002, 'Frigorífico San Ceferino', 'Frigorífico San Ceferino', 1, '30-99887766-1', '341 555-0187', '', 'Ruta 33 km 4',
        'Rosario', 'Proveedor', false, 0, false, 1, now(), false);
INSERT INTO corte (idcorte, codigo, corte, tipo, idcortemaestro, porcentaje, preciokg, independiente, creado, actualizado,
                   mayorista, encierrestock, habilitado, idalicuotaiva, alicuotaiva, nivel, pesable, puntostock, idmarca, idempresa)
SELECT v.id, v.cod, v.nombre, 'Elaborado', 0, 100, v.precio, 1, now(), now(), false, true, true, 4, 10.5, 0, v.pesable, 0, 0, 1
FROM (VALUES (9000011, 9911, 'Carne de cerdo', 7500, true), (9000012, 9912, 'Grasa de cerdo', 2800, true),
             (9000013, 9913, 'Condimento para chorizo', 15000, true), (9000015, 9915, 'Gaseosa cola', 2500, false),
             (9000016, 9916, 'Gaseosa lima', 2500, false), (9000017, 9917, 'Promo 2 gaseosas', 4200, false))
     AS v(id, cod, nombre, precio, pesable);
-- Compra de los ingredientes: da stock (20, 10 y 1 kg) y el precio de compra que usa el costeo.
INSERT INTO compras (idcompra, estado, fechacompra, idproveedor, tipocompra, observaciones, idsucursal, creado, creadopor, idempresa)
VALUES (9000011, '', now() - interval '1 hour', 9000002, 'Cortes', '', 2, now(), 9101, 1);
INSERT INTO corteporcompra (idcorteporcompra, idcompra, idcorte, idsucursal, preciokg, cantkg, creado, creadopor, balanza, idempresa)
VALUES (9000011, 9000011, 9000011, 2, 6000, 20, now(), 9101, false, 1),
       (9000012, 9000011, 9000012, 2, 2000, 10, now(), 9101, false, 1),
       (9000013, 9000011, 9000013, 2, 12000, 1, now(), 9101, false, 1);
INSERT INTO corteproveedor (idcorteproveedor, idcorte, idproveedor, ultimoprecio, fechaultimacompra, idempresa)
VALUES (9000011, 9000011, 9000002, 6000, now(), 1), (9000012, 9000012, 9000002, 2000, now(), 1),
       (9000013, 9000013, 9000002, 12000, now(), 1);
COMMIT;
