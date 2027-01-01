using System.Reflection;

namespace MailEdi.Delivery.WebDav;

public static class AssemblyReference
{
    public static Assembly Assembly => typeof(AssemblyReference).Assembly;
}
