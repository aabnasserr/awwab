// swift-tools-version:5.9
import PackageDescription

let package = Package(
    name: "Awwab",
    platforms: [.macOS(.v14)],
    targets: [
        .target(name: "AwwabCore"),
        .executableTarget(name: "Awwab", dependencies: ["AwwabCore"]),
        .executableTarget(name: "awwab-cli", dependencies: ["AwwabCore"]),
    ]
)
