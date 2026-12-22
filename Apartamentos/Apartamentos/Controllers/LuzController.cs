using Apartamentos.Data;
using Apartamentos.Models;
using Apartamentos.Services;
using Apartamentos.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Apartamentos.Controllers;

[Authorize]
public sealed class LuzController(ApplicationDbContext db, IConsultaRecibosService consulta, IReporteService reporte, ILogger<LuzController> log) : Controller
{
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var items=await db.Luces.Include(x=>x.Apartamentos).AsNoTracking().OrderBy(x=>x.IdLuz).ToListAsync(ct);
        return View(items);
    }
        public IActionResult Create() => View(new ServicioForm());
    [HttpPost,ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ServicioForm form,CancellationToken ct)
    {
        if(!ModelState.IsValid)return View(form);
        if(await db.Luces.AnyAsync(x=>x.IdLuz==form.Id,ct)){ModelState.AddModelError(nameof(form.Id),"El servicio ya existe.");return View(form);}
        db.Luces.Add(new Luz{IdLuz=form.Id,Titular=form.Titular,FechaVencimiento=form.FechaVencimiento,
            FechaPagar=form.FechaPagar,FechaInicioPago=form.FechaInicioPago,Pagar=form.Pagar});
        await db.SaveChangesAsync(ct);TempData["Mensaje"]="Servicio registrado.";return RedirectToAction(nameof(Index));
    }
        public async Task<IActionResult> Edit(long id,CancellationToken ct)
    {
        var x=await db.Luces.FindAsync(new object[]{id},ct);
        return x is null?NotFound():View(new ServicioForm{Id=x.IdLuz,Titular=x.Titular,
            FechaVencimiento=x.FechaVencimiento,FechaPagar=x.FechaPagar,FechaInicioPago=x.FechaInicioPago,Pagar=x.Pagar});
    }
    [HttpPost,ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(long id,ServicioForm form,CancellationToken ct)
    {
        if(id!=form.Id)return BadRequest();
        if(!ModelState.IsValid)return View(form);
        var x=await db.Luces.FindAsync(new object[]{id},ct);
        if(x is null)return NotFound();
        x.Titular=form.Titular;x.FechaVencimiento=form.FechaVencimiento;x.FechaPagar=form.FechaPagar;
        x.FechaInicioPago=form.FechaInicioPago;x.Pagar=form.Pagar;
        await db.SaveChangesAsync(ct);TempData["Mensaje"]="Cambios guardados.";return RedirectToAction(nameof(Index));
    }
    [HttpPost,ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(long id,CancellationToken ct)
    {
        var x=await db.Luces.Include(x=>x.Apartamentos).Include(x=>x.MontosLuz).AsSplitQuery().FirstOrDefaultAsync(x=>x.IdLuz==id,ct);
        if(x is null)return NotFound();
        if(x.Apartamentos.Any()||x.MontosLuz.Any()){TempData["Error"]="No se puede eliminar: hay apartamentos o montos vinculados.";return RedirectToAction(nameof(Index));}
        db.Luces.Remove(x);await db.SaveChangesAsync(ct);TempData["Mensaje"]="Servicio eliminado.";return RedirectToAction(nameof(Index));
    }
    [HttpPost,ValidateAntiForgeryToken]
    public async Task<IActionResult> ConsultarSinRegistrar(long id,CancellationToken ct)
    {
        if(!await db.Luces.AnyAsync(x=>x.IdLuz==id,ct))return NotFound();
        try
        {
            var r=await consulta.ConsultarAsync("luz",id,ct);
            TempData["Mensaje"]=$"NIS {id}: importe consultado {r.Monto:N2}; vencimiento {r.FechaVencimiento?.ToString("dd/MM/yyyy")??"no disponible"}. No se guardaron cambios.";
        }
        catch (SinRecibosPendientesException)
        {
            TempData["Mensaje"] = $"${id}: ICE no devolvio un recibo pendiente. No se modificaron fechas ni montos.";
        }
        catch(Exception ex){log.LogError(ex,"Error consulta sin registro {Id}",id);TempData["Error"]="No se pudo consultar la pagina oficial: "+ex.Message;}
        return RedirectToAction(nameof(Index));
    }
    [HttpPost,ValidateAntiForgeryToken]
    public async Task<IActionResult> ConsultarRegistrar(long id,CancellationToken ct)
    {
        var x=await db.Luces.FindAsync(new object[]{id},ct);if(x is null)return NotFound();
        try
        {
            var r=await consulta.ConsultarAsync("luz",id,ct);
            if(r.FechaVencimiento.HasValue)x.FechaVencimiento=r.FechaVencimiento.Value.Date;
            if(x.Pagar && r.Monto>0)
            {
                // Una consulta repetida del mismo día no debe duplicar el mismo importe.
                var hoy=DateTime.Today;
                var ya=await db.MontosLuz.AnyAsync(m=>m.IdLuz==id && m.FechaRegistro==hoy && m.Monto==r.Monto,ct);
                if(!ya)db.MontosLuz.Add(new MontoLuz{IdLuz=id,Monto=r.Monto,FechaRegistro=hoy});
            }
            await db.SaveChangesAsync(ct);
            TempData["Mensaje"]=$"Consulta terminada. Monto: {r.Monto:N2}. No es un pago bancario.";
        }
        catch (SinRecibosPendientesException)
        {
            TempData["Mensaje"] = $"${id}: sin recibos pendientes en ICE. No hay datos nuevos que guardar.";
        }
        catch(Exception ex){log.LogError(ex,"Error de consulta luz: {Id}",id);TempData["Error"]="Consulta automatica no completada: "+ex.Message;}
        return RedirectToAction(nameof(Index));
    }
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ActualizarFechas(CancellationToken ct)
    {
        // Igual que el proyecto anterior: solo servicios con Pagar=true.
        // ConsultarLoteAsync reutiliza Chrome para todos los NIS.
        var servicios = await db.Luces.Where(x => x.Pagar)
            .OrderBy(x => x.IdLuz).ToListAsync(ct);
        if (servicios.Count == 0)
        {
            TempData["Mensaje"] = "No hay servicios marcados para pagar.";
            return RedirectToAction(nameof(Index));
        }

        IReadOnlyList<ResultadoConsultaLote> consultas;
        try
        {
            consultas = await consulta.ConsultarLoteAsync("luz",
                servicios.Select(x => x.IdLuz).ToArray(), ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            log.LogError(ex, "No se pudo iniciar la actualizacion masiva de fechas Luz");
            TempData["Error"] = "No se pudo consultar ICE: " + ex.Message;
            return RedirectToAction(nameof(Index));
        }

        var porId = servicios.ToDictionary(x => x.IdLuz);
        int actualizados = 0, sinCambio = 0, sinFecha = 0, sinPendientes = 0, fallidos = 0;
        foreach (var consultaItem in consultas)
        {
            ct.ThrowIfCancellationRequested();
            if (consultaItem.SinPendientes)
            {
                sinPendientes++;
                continue;
            }
            if (consultaItem.Error is not null || consultaItem.Resultado is null)
            {
                fallidos++;
                continue;
            }
            if (!consultaItem.Resultado.FechaVencimiento.HasValue)
            {
                sinFecha++;
                continue;
            }
            var fecha = consultaItem.Resultado.FechaVencimiento.Value.Date;
            var servicio = porId[consultaItem.NumeroServicio];
            if (servicio.FechaVencimiento?.Date == fecha)
            {
                sinCambio++;
                continue;
            }
            servicio.FechaVencimiento = fecha;
            await db.SaveChangesAsync(ct);
            actualizados++;
        }

        TempData["Mensaje"] = $"Fechas actualizadas: {actualizados}. Sin cambios: {sinCambio}. Sin fecha: {sinFecha}. Sin pendientes: {sinPendientes}. Consultas fallidas: {fallidos}.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost,ValidateAntiForgeryToken]
    public async Task<IActionResult> AvanzarPeriodo(CancellationToken ct)
    {
        var items=await db.Luces.ToListAsync(ct);
        foreach(var x in items)
        {
            if(x.FechaPagar.HasValue)while(x.FechaPagar.Value.Date<DateTime.Today)x.FechaPagar=x.FechaPagar.Value.AddMonths(1);
            if(x.FechaInicioPago.HasValue)while(x.FechaInicioPago.Value.Date<DateTime.Today)x.FechaInicioPago=x.FechaInicioPago.Value.AddMonths(1);
        }
        await db.SaveChangesAsync(ct);TempData["Mensaje"]="Fechas de ciclo de pago actualizadas.";
        return RedirectToAction(nameof(Index));
    }
    public async Task<IActionResult> Descargar(bool montos=false,CancellationToken ct=default)
    {
        try
        {
            var pdf=await reporte.GenerarServiciosAsync(false,montos,ct);
            return File(pdf,"application/pdf",montos?"Montos_luz.pdf":"Servicios_luz.pdf");
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Error al generar el PDF de Luz");
            TempData["Error"] = "No se pudo generar el PDF. Revise el registro de errores.";
            return RedirectToAction(nameof(Index));
        }
    }

    // Alternativa para cuando la pagina oficial no permita automatizar la consulta.
    // El usuario verifica el recibo en la pagina oficial y registra el dato visto.
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RegistrarManual(long id, decimal monto, DateTime? vencimiento, CancellationToken ct)
    {
        var servicio = await db.Luces.FindAsync(new object[] { id }, ct);
        if (servicio is null) return NotFound();
        if (!servicio.Pagar) { TempData["Error"] = "Active 'Pagar' en este servicio antes de registrar montos."; return RedirectToAction(nameof(Index)); }
        if (monto <= 0 || monto > 1000000000m)
        {
            TempData["Error"] = "Monto no valido; revise el recibo oficial.";
            return RedirectToAction(nameof(Index));
        }
        if (vencimiento.HasValue) servicio.FechaVencimiento = vencimiento.Value.Date;
        var hoy = DateTime.Today;
        var existe = await db.MontosLuz.AnyAsync(x => x.IdLuz == id && x.FechaRegistro == hoy && x.Monto == monto, ct);
        if (!existe)
            db.MontosLuz.Add(new MontoLuz { IdLuz = id, Monto = monto, FechaRegistro = hoy });
        await db.SaveChangesAsync(ct);
        TempData["Mensaje"] = existe ? "Ese monto ya estaba registrado hoy; no se duplico." : "Monto verificado manualmente y registrado.";
        return RedirectToAction(nameof(Index));
    }

}
