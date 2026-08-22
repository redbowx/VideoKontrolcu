using System.Globalization;

namespace VideoKontrolcu.UI;

/// <summary>
/// Gereksiz ondalik gostermeyen sayi kutusu: 5 degeri "5,0" degil "5" olarak,
/// 5,5 degeri ise "5,5" olarak gorunur.
/// </summary>
public sealed class DecimalBox : NumericUpDown
{
    public DecimalBox()
    {
        // Ondalik ayristirmaya izin verilir; gosterimi asagida biz belirliyoruz.
        DecimalPlaces = 1;
    }

    protected override void UpdateEditText()
    {
        if (UserEdit) ParseEditText();

        ChangingText = true;
        Text = Format(Value);
    }

    private static string Format(decimal value) =>
        value == decimal.Truncate(value)
            ? value.ToString("0", CultureInfo.CurrentCulture)
            : value.ToString("0.#", CultureInfo.CurrentCulture);
}
