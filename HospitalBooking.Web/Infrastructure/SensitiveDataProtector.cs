using HospitalBooking.Web.Models.Interfaces;
using Microsoft.AspNetCore.DataProtection;

namespace HospitalBooking.Web.Infrastructure;

public class SensitiveDataProtector : ISensitiveDataProtector
{
    private readonly IDataProtector _protector;

    public SensitiveDataProtector(IDataProtectionProvider provider)
    {
        _protector = provider.CreateProtector("HospitalBooking.SensitiveData.v1");
    }

    public string? Protect(string? plainText)
        => string.IsNullOrWhiteSpace(plainText) ? null : _protector.Protect(plainText.Trim());

    public string? Unprotect(string? cipherText)
    {
        if (string.IsNullOrWhiteSpace(cipherText))
            return null;
        try
        {
            return _protector.Unprotect(cipherText);
        }
        catch
        {
            return null;
        }
    }

    public string Mask(string? plainText)
    {
        if (string.IsNullOrWhiteSpace(plainText))
            return string.Empty;
        var clean = plainText.Trim();
        if (clean.Length <= 4)
            return new string('*', clean.Length);
        return new string('*', clean.Length - 4) + clean[^4..];
    }
}
