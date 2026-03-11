using Serilog;
using System.Net.Mail;
using System.Net.Mime;

namespace teltripAPI
{
    public static class EmailTemplateLoader
    {
        public static string LoadTemplate(string templateName)
        {
            var filePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "MailTemplates", $"{templateName}.html");

            Log.Information("File we are looking into : "+ filePath);

            if (!File.Exists(filePath))
                throw new FileNotFoundException($"Email template '{templateName}' not found.");

            return File.ReadAllText(filePath);
        }

        public static string PopulateTemplate(string template, Dictionary<string, string> values)
        {
            foreach (var kvp in values)
            {
                template = template.Replace($"{{{{{kvp.Key}}}}}", kvp.Value);
            }

            return template;
        }

        public static Attachment LoadLogoAttachment()
        {
            var filePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "MailTemplates", "logo.png");

            if (!File.Exists(filePath))
                throw new FileNotFoundException($"Logo file 'logo.png' not found in MailTemplates folder.");

            var logoAttachment = new Attachment(filePath)
            {
                ContentId = "LogoImage",
                ContentDisposition =
        {
            Inline = true,
            DispositionType = DispositionTypeNames.Inline
        }
            };

            return logoAttachment;
        }

    }
}
