using System.Reflection;

namespace MailEdi.Service;

public static class AssemblyReference
{
    public static Assembly Assembly => typeof(AssemblyReference).Assembly;
}
