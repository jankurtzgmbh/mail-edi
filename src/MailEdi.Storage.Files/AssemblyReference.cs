using System.Reflection;

namespace MailEdi.Storage.Files;

public static class AssemblyReference
{
    public static Assembly Assembly => typeof(AssemblyReference).Assembly;
}
