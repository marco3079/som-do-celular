// swift-tools-version: 6.0
import PackageDescription

let package = Package(
    name: "SomDoCelular",
    platforms: [.iOS(.v16)],
    products: [
        .library(name: "SomDoCelular", targets: ["SomDoCelular"]),
        .library(name: "Transmissao", targets: ["Transmissao"]),
    ],
    targets: [
        .target(name: "Protocolo"),
        .target(name: "SomDoCelular", dependencies: ["Protocolo"]),
        .target(name: "Transmissao", dependencies: ["Protocolo"]),
    ],
    swiftLanguageModes: [.v5]
)
