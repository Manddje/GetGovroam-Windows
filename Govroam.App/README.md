# Govroam App
The getgovroam WPF app

## Structure
* Brand.cs: the settings of this app (name, client id, discovery and update addresses)
* Govroam.App.csproj: name and icon; everything else comes from ..\Roam.App\Roam.App.props
* Styling/Styling.xaml: app specific styling resources, like the background color
* logo.png, logo-*.svg, application-icon.png, getgovroam.ico

The startup code (App.xaml) is shared and lives in ..\Roam.App.
