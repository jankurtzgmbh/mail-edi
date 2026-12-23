using System.Reflection;

namespace MailEdi.Export.Xml;

public static class AssemblyReference
{
    public static Assembly Assembly => typeof(AssemblyReference).Assembly;
}
