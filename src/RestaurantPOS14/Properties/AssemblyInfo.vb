Imports System.Diagnostics
Imports System.Reflection
Imports System.Runtime.CompilerServices
Imports System.Runtime.InteropServices
Imports System.Runtime.Versioning
Imports System.Security
Imports System.Security.Permissions

#If POS_ONLINE_EDITION Then
<Assembly: System.Reflection.AssemblyTitleAttribute("Restaurant POS Online")>
<Assembly: System.Reflection.AssemblyMetadataAttribute("PosEdition", "Online")>
#Else
<Assembly: System.Reflection.AssemblyTitleAttribute("Restaurant POS Standard")>
<Assembly: System.Reflection.AssemblyMetadataAttribute("PosEdition", "Standard")>
#End If
<Assembly: System.Runtime.InteropServices.ComVisibleAttribute(False)>
<Assembly: System.Reflection.AssemblyDescriptionAttribute("Warning: Please do not distribute this computer program without permission of its owner. Unauthorized reproduction or distribution of this program, or any portion of it, may result in severe civil and criminal penalties, and will be prosecuted under the maximum extent possible under law.")>
<Assembly: System.Reflection.AssemblyFileVersionAttribute("14.1.5.22")>
<Assembly: System.Runtime.InteropServices.GuidAttribute("7aac41b1-f70d-4007-814d-b6f1ef9ab4d9")>
<Assembly: System.Reflection.AssemblyTrademarkAttribute("")>
<Assembly: System.Reflection.AssemblyCopyrightAttribute("Copyright ©  2024")>
#If POS_ONLINE_EDITION Then
<Assembly: System.Reflection.AssemblyProductAttribute("Restaurant POS Online")>
#Else
<Assembly: System.Reflection.AssemblyProductAttribute("Restaurant POS Standard")>
#End If
<Assembly: System.Reflection.AssemblyCompanyAttribute("Developed By : HI Tech Computers")>
<Assembly: System.Reflection.AssemblyVersionAttribute("14.1.5.0")>
