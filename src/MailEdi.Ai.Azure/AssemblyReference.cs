using System.Reflection;

namespace MailEdi.Ai.Azure;

public static class AssemblyReference
{
    public static Assembly Assembly => typeof(AssemblyReference).Assembly;
}
