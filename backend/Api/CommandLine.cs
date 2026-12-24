using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security;
using System.Text.Json;
using System.Xml;
using Microsoft.CSharp.RuntimeBinder;

namespace PriceWatch.Scheduler;

internal sealed class CommandLine(TextWriter output, TextWriter errors)
{
    public int Write(ScheduleResult result, string? successMessage = null) => result switch
    {
        TaskStatus status => Success(successMessage ?? JsonSerializer.Serialize(status, JsonSerializerOptions.Web)),
        ScheduleError error => Fail(error.Message),
    };

    public int Success(string message)
    {
        output.WriteLine(message);
        return 0;
    }

    public int Fail(string message)
    {
        errors.WriteLine(message);
        return 1;
    }

    // Let unexpected exceptions propagate with their original stack trace.
    public static string? DescribeFailure(Exception error) => error switch
    {
        COMException or UnauthorizedAccessException =>
            $"Windows Task Scheduler failed (0x{error.HResult:X8}): {error.Message.Trim()}",
        IOException or Win32Exception or SecurityException => error.Message,
        InvalidOperationException or ArgumentException or XmlException or RuntimeBinderException => error.Message,
        _ => null,
    };
}
