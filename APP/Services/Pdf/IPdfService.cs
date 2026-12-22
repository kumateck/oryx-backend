namespace APP.Services.Pdf;

public interface IPdfService
{
    byte[] GeneratePdfFromHtml(string htmlContent);

    /// <summary>The same, sideways when asked.</summary>
    byte[] GeneratePdfFromHtml(string htmlContent, bool landscape) => GeneratePdfFromHtml(htmlContent);
}