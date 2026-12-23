using System.Reflection;

namespace MailEdi.Documents;

public static class AssemblyReference
{
    public static Assembly Assembly => typeof(AssemblyReference).Assembly;
}
