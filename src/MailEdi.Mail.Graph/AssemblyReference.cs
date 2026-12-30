using System.Reflection;

namespace MailEdi.Mail.Graph;

public static class AssemblyReference
{
    public static Assembly Assembly => typeof(AssemblyReference).Assembly;
}
