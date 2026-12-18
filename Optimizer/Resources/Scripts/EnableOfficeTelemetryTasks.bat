schtasks /change /tn "\Microsoft\Office\OfficeTelemetryAgentFallBack2016" /enable
schtasks /change /tn "\Microsoft\Office\OfficeTelemetryAgentLogOn2016" /enable
schtasks /change /tn "\Microsoft\Office\OfficeTelemetryAgentFallBack" /enable
schtasks /change /tn "\Microsoft\Office\OfficeTelemetryAgentLogOn" /enable

reg delete "HKCU\SOFTWARE\Microsoft\Office\15.0\Outlook\Options\Mail" /v "EnableLogging" /f
reg delete "HKCU\SOFTWARE\Microsoft\Office\16.0\Outlook\Options\Mail" /v "EnableLogging" /f
reg delete "HKCU\SOFTWARE\Microsoft\Office\15.0\Outlook\Options\Calendar" /v "EnableCalendarLogging" /f
reg delete "HKCU\SOFTWARE\Microsoft\Office\16.0\Outlook\Options\Calendar" /v "EnableCalendarLogging" /f
reg delete "HKCU\SOFTWARE\Microsoft\Office\15.0\Word\Options" /v "EnableLogging" /f
reg delete "HKCU\SOFTWARE\Microsoft\Office\16.0\Word\Options" /v "EnableLogging" /f
reg delete "HKCU\SOFTWARE\Policies\Microsoft\Office\15.0\OSM" /v "EnableLogging" /f
reg delete "HKCU\SOFTWARE\Policies\Microsoft\Office\16.0\OSM" /v "EnableLogging" /f
reg delete "HKCU\SOFTWARE\Policies\Microsoft\Office\15.0\OSM" /v "EnableUpload" /f
reg delete "HKCU\SOFTWARE\Policies\Microsoft\Office\16.0\OSM" /v "EnableUpload" /f
reg delete "HKCU\SOFTWARE\Microsoft\Office\Common\ClientTelemetry" /v "DisableTelemetry" /f
reg delete "HKCU\SOFTWARE\Microsoft\Office\16.0\Common\ClientTelemetry" /v "DisableTelemetry" /f
reg delete "HKCU\SOFTWARE\Microsoft\Office\Common\ClientTelemetry" /v "VerboseLogging" /f
reg delete "HKCU\SOFTWARE\Microsoft\Office\16.0\Common\ClientTelemetry" /v "VerboseLogging" /f
reg delete "HKCU\SOFTWARE\Microsoft\Office\15.0\Common" /v "QMEnable" /f
reg delete "HKCU\SOFTWARE\Microsoft\Office\16.0\Common" /v "QMEnable" /f
reg delete "HKCU\SOFTWARE\Microsoft\Office\15.0\Common\Feedback" /v "Enabled" /f
reg delete "HKCU\SOFTWARE\Microsoft\Office\16.0\Common\Feedback" /v "Enabled" /f
