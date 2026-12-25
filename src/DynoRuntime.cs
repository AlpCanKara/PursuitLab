using System;
using System.IO;
using System.Runtime.InteropServices;

internal static class DynoRuntime
{
    [DllImport("chakra.dll")] private static extern uint JsCreateRuntime(uint attributes,IntPtr callback,out IntPtr runtime);
    [DllImport("chakra.dll")] private static extern uint JsCreateContext(IntPtr runtime,out IntPtr context);
    [DllImport("chakra.dll")] private static extern uint JsSetCurrentContext(IntPtr context);
    [DllImport("chakra.dll")] private static extern uint JsDisposeRuntime(IntPtr runtime);
    [DllImport("chakra.dll",CharSet=CharSet.Unicode)] private static extern uint JsRunScript(string script,UIntPtr source,
        string sourceUrl,out IntPtr result);
    [DllImport("chakra.dll")] private static extern uint JsStringToPointer(IntPtr result,out IntPtr text,out UIntPtr length);
    [DllImport("chakra.dll")] private static extern uint JsGetAndClearException(out IntPtr result);
    [DllImport("chakra.dll")] private static extern uint JsConvertValueToString(IntPtr value,out IntPtr result);

    private static void Check(uint code)
    {
        if(code!=0)throw new InvalidDataException("Dyno hesaplama motoru hata verdi (0x"+code.ToString("X") + ").");
    }

    internal static string Evaluate(string engine,string input)
    {
        IntPtr runtime;
        Check(JsCreateRuntime(0,IntPtr.Zero,out runtime));
        try
        {
            IntPtr context,result;
            Check(JsCreateContext(runtime,out context));
            Check(JsSetCurrentContext(context));
            uint code=JsRunScript(engine+"\nJSON.stringify(runDyno("+input+"));",UIntPtr.Zero,"PursuitLabDyno.js",out result);
            if(code!=0)
            {
                IntPtr exception,description;
                if(JsGetAndClearException(out exception)==0&&JsConvertValueToString(exception,out description)==0)
                    throw new InvalidDataException(Text(description));
                Check(code);
            }
            return Text(result);
        }
        finally
        {
            JsSetCurrentContext(IntPtr.Zero);
            JsDisposeRuntime(runtime);
        }
    }

    private static string Text(IntPtr value)
    {
        IntPtr text;
        UIntPtr length;
        Check(JsStringToPointer(value,out text,out length));
        return Marshal.PtrToStringUni(text,checked((int)length.ToUInt64()));
    }
}
