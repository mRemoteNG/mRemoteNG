using System;
using System.ComponentModel;
using System.Globalization;
using mRemoteNG.Connection;
using mRemoteNG.Connection.Protocol;
using mRemoteNG.Connection.Protocol.Terminal;
using mRemoteNG.Resources.Language;

namespace mRemoteNG.Tools
{
    public class TerminalBackendTypeConverter() : EnumConverter(typeof(TerminalBackend))
    {
        public override bool GetStandardValuesSupported(ITypeDescriptorContext? context)
        {
            return true;
        }

        public override bool GetStandardValuesExclusive(ITypeDescriptorContext? context)
        {
            return true;
        }

        public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext? context)
        {
            bool includeCsSsh = context?.Instance is not AbstractConnectionRecord record ||
                                record.Protocol != ProtocolType.SSH1;

            TerminalBackend[] values = includeCsSsh
                ? [TerminalBackend.PuttyNg, TerminalBackend.WindowsTerminal, TerminalBackend.CsSsh]
                : [TerminalBackend.PuttyNg, TerminalBackend.WindowsTerminal];

            return new StandardValuesCollection(values);
        }

        public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType)
        {
            return destinationType == typeof(string) || base.CanConvertTo(context, destinationType);
        }

        public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type? destinationType)
        {
            if (destinationType == typeof(string) && value is TerminalBackend backend)
            {
                return backend switch
                {
                    TerminalBackend.PuttyNg => Language.TerminalBackendPuttyNg,
                    TerminalBackend.WindowsTerminal => Language.TerminalBackendWindowsTerminal,
                    TerminalBackend.CsSsh => Language.TerminalBackendCsSsh,
                    _ => backend.ToString()
                };
            }

            return base.ConvertTo(context, culture, value, destinationType);
        }

        public override bool CanConvertFrom(ITypeDescriptorContext? context, Type? sourceType)
        {
            return sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);
        }

        public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object? value)
        {
            if (value is not string stringValue)
                return base.ConvertFrom(context, culture, value);

            if (stringValue == Language.TerminalBackendPuttyNg) return TerminalBackend.PuttyNg;
            if (stringValue == Language.TerminalBackendWindowsTerminal) return TerminalBackend.WindowsTerminal;
            if (stringValue == Language.TerminalBackendCsSsh) return TerminalBackend.CsSsh;

            return base.ConvertFrom(context, culture, value);
        }
    }
}
