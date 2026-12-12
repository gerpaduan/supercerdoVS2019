# Clientes y proveedores

## Objetivo

Registrar mantenimiento, consultas, condiciones comerciales y relaciones operativas.

## Secciones

- Altas y ediciones
- Datos obligatorios
- Busquedas y filtros
- Impacto en otros modulos
- Cuenta corriente reservada (ver abajo)

## Cuenta corriente reservada

Una persona (cliente, proveedor o empleado) puede marcarse como "Cuenta corriente reservada" (`Persona.CtaCteReservada`, `personas.ctactereservada` / `Personas.ctaCteReservada`; switch en `Personas/Editar` y en el alta rapida, visible solo para admin o `formCtaCteReservada`). Decision y alcance completos en `docs/DECISIONS.md` (2026-10-01). Desde 2026-11-10 el permiso es `formCtaCteReservada` ("Ver cuentas corrientes reservadas", idform 9003); `formCtasCtes` ("Cuentas corrientes", idform 17) paso a significar solo entrar al listado y a la cuenta de una persona (`docs/DECISIONS.md`, 2026-11-10).

- **Autorizado** (admin o `formCtaCteReservada`): ve todo.
- **Restringido** (cualquier otro): puede venderle, cobrarle y pagarle desde el POS y la persona aparece en los buscadores, pero solo ve: sus **ventas** (`idvendedor`), de cualquier caja (2026-12-12; con ellas puede todo lo que permiten sus permisos, como con cualquier cliente), y los Pagos/MovCtaCte que creo el mismo (`creadopor`) con `creado >=` hora de apertura de su caja abierta (sin caja abierta, ninguno). El extracto no muestra saldo (`***`). **Compras y Stock (incluido Pesaje) NO se ocultan** (cambio 2026-10-15, ver `docs/DECISIONS.md`): quien tiene acceso a esas pantallas ve y edita todos sus registros, sea o no reservado el proveedor; la reserva es solo para la cuenta corriente.
- Avisos: el restringido ve una alerta en el extracto y en cobro/pago, la etiqueta "Reservada" en el POS y una nota en los listados; el autorizado ve la etiqueta "Reservada" junto al nombre (detalle en `docs/DECISIONS.md`, 2026-10-01).
- Los empleados nacen reservados (`EmpleadoPg.Agregar`); el admin lo puede destildar.
- Implementacion: `WebCore/Services/CtaCteReservadaService.cs` (quien esta restringido, operador y apertura de caja), `IPersonaRepository.idsPersonasReservadas`/`idsRegistrosOcultos` (una consulta por tabla, ambos motores), `[ProtegerRegistroReservado]` para acceso directo por id (Ventas y Pagos; Compras/Stock ya no lo usan); Facturas filtra en SQL. `RestriccionCtaCteReservada.TablaCompras` y su rama en `idsRegistrosOcultos` quedan sin uso.
- `Persona.CtaCte` (flag viejo) queda en la base sin efecto funcional y sin switch.
