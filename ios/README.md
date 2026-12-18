# Three-D Velocity for iOS and iPadOS

Work in progress. An iPhone and iPad app host for the game, built on the platform layer in
`shared/BPCSharedComponent/Platform` (input, audio, speech, desktop). Nothing here changes the
Windows, Mac or Linux builds.

Status: project scaffold only. It builds for the iOS simulator; the iOS backends are not written yet.

## Building

Needs the .NET SDK with the `ios` workload (`dotnet workload install ios`) and an Xcode that matches
the workload (the 27.3 workload needs Xcode 27.3):

    export DEVELOPER_DIR=/Applications/Xcode.app/Contents/Developer
    cd ios/ThreeDVelocity.iOS
    dotnet build -f net11.0-ios -r iossimulator-arm64

## License

AGPL-3.0, as the rest of the repository. Three-D Velocity is by Munawar Bijani and his team; the
updated version is by dark-inversion. See the main README for credits.
