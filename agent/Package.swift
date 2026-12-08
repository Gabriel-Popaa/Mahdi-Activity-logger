// swift-tools-version:5.10
import PackageDescription

let package = Package(
    name: "ActivityAgent",
    platforms: [.macOS(.v13)],
    targets: [
        .executableTarget(
            name: "ActivityAgent",
            path: "Sources/ActivityAgent",
            linkerSettings: [.linkedLibrary("sqlite3")]
        )
    ]
)
