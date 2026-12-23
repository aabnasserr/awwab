import CoreLocation
import AwwabCore

/// One-shot location lookup with a cached fallback (Cairo until the first fix).
@MainActor
final class LocationProvider: NSObject, CLLocationManagerDelegate {
    private let manager = CLLocationManager()
    private var completion: ((Coordinates, String?) -> Void)?

    static var cached: (Coordinates, String)? {
        let d = UserDefaults.standard
        guard d.object(forKey: "lat") != nil else { return nil }
        return (Coordinates(latitude: d.double(forKey: "lat"), longitude: d.double(forKey: "lng")),
                d.string(forKey: "place") ?? "")
    }

    var denied: Bool { [.denied, .restricted].contains(manager.authorizationStatus) }

    func request(_ completion: @escaping (Coordinates, String?) -> Void) {
        self.completion = completion
        manager.delegate = self
        manager.desiredAccuracy = kCLLocationAccuracyKilometer
        switch manager.authorizationStatus {
        case .notDetermined: manager.requestWhenInUseAuthorization()
        case .denied, .restricted: break
        default: manager.requestLocation()
        }
    }

    nonisolated func locationManagerDidChangeAuthorization(_ manager: CLLocationManager) {
        let status = manager.authorizationStatus
        if status == .authorizedAlways || status == .authorized { manager.requestLocation() }
    }

    nonisolated func locationManager(_ manager: CLLocationManager, didUpdateLocations locations: [CLLocation]) {
        guard let loc = locations.last else { return }
        Task { @MainActor in self.resolve(loc) }
    }

    nonisolated func locationManager(_ manager: CLLocationManager, didFailWithError error: Error) {}

    private func resolve(_ loc: CLLocation) {
        let coords = Coordinates(latitude: loc.coordinate.latitude, longitude: loc.coordinate.longitude)
        CLGeocoder().reverseGeocodeLocation(loc, preferredLocale: Locale(identifier: "ar_EG")) { marks, _ in
            let place = marks?.first.flatMap { $0.locality ?? $0.administrativeArea }
            Task { @MainActor in
                let d = UserDefaults.standard
                d.set(coords.latitude, forKey: "lat")
                d.set(coords.longitude, forKey: "lng")
                if let place { d.set(place, forKey: "place") }
                self.completion?(coords, place)
            }
        }
    }
}
