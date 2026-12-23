import Foundation

/// Reads one of the JSON files in data/, which ship inside the app and are shared with Windows.
enum AppData {
    static func load<T: Decodable>(_ name: String, as type: T.Type) -> T {
        guard let url = Bundle.main.url(forResource: name, withExtension: "json"),
              let data = try? Data(contentsOf: url),
              let value = try? JSONDecoder().decode(T.self, from: data)
        else { fatalError("\(name).json is missing from the app bundle") }
        return value
    }
}

/// How a country's authority sets Fajr and Isha. Asr always uses the majority shadow length (1).
public struct CalculationMethod: Decodable, Sendable, Identifiable, Hashable {
    public let id: String
    public let name: String
    /// The sun's angle below the horizon.
    public let fajr: Double
    public let isha: Double
    /// When above zero, Isha is this long after Maghrib instead.
    public let ishaMinutes: Int
}

public struct City: Decodable, Sendable, Identifiable, Hashable {
    public let name: String
    public let lat: Double
    public let lng: Double
    public let method: String
    public var id: String { name }
    public var coordinates: Coordinates { Coordinates(latitude: lat, longitude: lng) }
}

public enum Places {
    private struct File: Decodable { let methods: [CalculationMethod]; let cities: [City] }
    private static let file = AppData.load("places", as: File.self)

    public static var methods: [CalculationMethod] { file.methods }
    public static var cities: [City] { file.cities }

    /// The chosen method, or for "auto" the one used where the nearest listed city is.
    public static func method(_ id: String, at c: Coordinates) -> CalculationMethod {
        if let chosen = methods.first(where: { $0.id == id }) { return chosen }
        let (city, km) = nearest(to: c)
        let auto = km < 1000 ? city.method : "mwl"
        return methods.first { $0.id == auto } ?? methods[0]
    }

    public static func nearest(to c: Coordinates) -> (city: City, km: Double) {
        cities.map { ($0, distance(c, $0.coordinates)) }.min { $0.1 < $1.1 }!
    }

    private static func distance(_ a: Coordinates, _ b: Coordinates) -> Double {
        let rad = Double.pi / 180
        let dLat = (b.latitude - a.latitude) * rad, dLng = (b.longitude - a.longitude) * rad
        let h = pow(sin(dLat / 2), 2) + cos(a.latitude * rad) * cos(b.latitude * rad) * pow(sin(dLng / 2), 2)
        return 6371 * 2 * atan2(h.squareRoot(), (1 - h).squareRoot())
    }
}
