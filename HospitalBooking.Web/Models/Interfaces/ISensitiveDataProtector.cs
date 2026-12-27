namespace HospitalBooking.Web.Models.Interfaces;

public interface ISensitiveDataProtector
{
    string? Protect(string? plainText);
    string? Unprotect(string? cipherText);
    string Mask(string? plainText);
}
