using Garaj.Application.Subscriptions;
using Garaj.Domain.Enums;
using Garaj.Domain.Rules;

namespace Garaj.Tests;

/// <summary>
/// Lo que el taller lee en la franja de cobro.
///
/// Se prueba el texto y no solo el estado porque el aviso dicta qué escribir en el depósito:
/// un depósito con el mes equivocado, o sin el nombre del taller, es el que después nadie sabe
/// a quién aplicarle, y mientras no se sepa no se le corre la fecha a nadie.
/// </summary>
public class AvisoDeCobroTests
{
    private static SubscriptionStatus Estado(
        SubscriptionState state, DateOnly? paidThrough, DateOnly? readOnlyOn = null) =>
        new(state, paidThrough, null, readOnlyOn, null, null);

    /// <summary>
    /// El mes que se pide escribir es el que cubre el pago —el que sigue a lo ya pagado—, y no
    /// el del calendario: el que paga tarde sigue pagando el mes que debe.
    /// </summary>
    [Theory]
    // Vence el 31 de agosto: lo que se deposita es septiembre.
    [InlineData(2026, 8, 31, "Mensualidad de septiembre")]
    // Venció el 31 de julio y paga tarde: sigue siendo agosto lo que debe.
    [InlineData(2026, 7, 31, "Mensualidad de agosto")]
    // El salto de año no se cuenta solo.
    [InlineData(2026, 12, 31, "Mensualidad de enero")]
    public void Dice_que_mes_se_esta_pagando(int anio, int mes, int dia, string esperado)
    {
        var aviso = SubscriptionMessages.Describe(
            Estado(SubscriptionState.DueSoon, new DateOnly(anio, mes, dia)), "Taller El Progreso");

        Assert.Contains($"«{esperado} · Taller El Progreso»", aviso);
        Assert.Contains("9824-2108", aviso);
    }

    /// <summary>
    /// Los cuatro estados que avisan llevan las instrucciones. El que está al día no lee nada:
    /// pedirle datos de depósito a quien no debe es ruido.
    /// </summary>
    [Theory]
    [InlineData(SubscriptionState.DueSoon)]
    [InlineData(SubscriptionState.Grace)]
    [InlineData(SubscriptionState.ReadOnly)]
    public void El_que_debe_recibe_las_instrucciones(SubscriptionState state)
    {
        var aviso = SubscriptionMessages.Describe(
            Estado(state, new DateOnly(2026, 8, 31), new DateOnly(2026, 9, 6)), "Taller El Progreso");

        Assert.Contains("escriba en la descripción", aviso);
        Assert.Contains("9824-2108", aviso);
    }

    [Fact]
    public void El_que_esta_al_dia_no_lee_nada()
    {
        var aviso = SubscriptionMessages.Describe(
            Estado(SubscriptionState.Active, new DateOnly(2026, 8, 31)), "Taller El Progreso");

        Assert.Equal(string.Empty, aviso);
    }

    /// <summary>
    /// El suspendido no deposita: lo suyo se destrabó a mano y se vuelve a destrabar a mano, así
    /// que lo único que necesita es a quién llamar.
    /// </summary>
    [Fact]
    public void El_suspendido_recibe_el_telefono_y_no_el_deposito()
    {
        var aviso = SubscriptionMessages.Describe(
            Estado(SubscriptionState.Suspended, new DateOnly(2026, 8, 31)), "Taller El Progreso");

        Assert.Contains("9824-2108", aviso);
        Assert.DoesNotContain("escriba en la descripción", aviso);
    }

    /// <summary>
    /// Sin nombre de taller el aviso sigue sirviendo: se pide la mensualidad del mes y ya. Pasa
    /// en el 402, que lo arma un middleware, y no puede quedar un «Mensualidad · » colgando.
    /// </summary>
    [Fact]
    public void Sin_nombre_del_taller_no_queda_un_separador_suelto()
    {
        var aviso = SubscriptionMessages.Describe(
            Estado(SubscriptionState.ReadOnly, new DateOnly(2026, 8, 31)), null);

        Assert.Contains("«Mensualidad de septiembre»", aviso);
        Assert.DoesNotContain("·", aviso);
    }
}
