using System.Reflection;

namespace MailEdi.Mail.Mime;

public static class AssemblyReference
{
    public static Assembly Assembly => typeof(AssemblyReference).Assembly;
}
