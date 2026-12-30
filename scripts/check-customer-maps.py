"""Run inside the API container: python /app/scripts/check-customer-maps.py.

Uses the container's existing CustomerPlaces settings and outbound IP. Makes
three bounded Google lookups for public landmarks, never a booking. Prints
only allowlisted results; never provider text, keys, URLs or addresses.
"""
import json
import os
import sys
import urllib.error
import urllib.parse
import urllib.request


def category(data):
    if not isinstance(data, dict):
        return "INVALID_RESPONSE"
    error = data.get("error")
    if isinstance(error, dict):
        reasons = {
            "API_KEY_IP_ADDRESS_BLOCKED": "SOURCE_IP_BLOCKED",
            "API_KEY_HTTP_REFERRER_BLOCKED": "SOURCE_REFERRER_BLOCKED",
            "API_KEY_SERVICE_BLOCKED": "API_NOT_ALLOWED",
            "SERVICE_DISABLED": "API_DISABLED",
            "BILLING_DISABLED": "BILLING_DISABLED",
            "API_KEY_INVALID": "KEY_INVALID",
        }
        details = error.get("details", [])
        if isinstance(details, list):
            for detail in details:
                reason = detail.get("reason") if isinstance(detail, dict) else None
                if isinstance(reason, str) and reason in reasons:
                    return reasons[reason]
    text = str(data.get("error_message") or (error.get("message") if isinstance(error, dict) else "") or "").lower()
    for fragment, result in (
        ("enable billing", "BILLING_REQUIRED"),
        ("billing has not been enabled", "BILLING_REQUIRED"),
        ("this ip, site or mobile application is not authorized", "SOURCE_NOT_ALLOWED"),
        ("referer restrictions", "KEY_WEB_RESTRICTION"),
        ("not authorized to use this api", "API_NOT_ALLOWED"),
        ("api key is invalid", "KEY_INVALID"),
    ):
        if fragment in text:
            return result
    if data.get("status") in ("OVER_QUERY_LIMIT", "OVER_DAILY_LIMIT") or isinstance(error, dict) and error.get("code") == 429:
        return "PROVIDER_RATE_LIMIT"
    return "UPSTREAM_REJECTED"


def probe(operation, request, transport):
    try:
        try:
            response = transport(request, timeout=8)
        except urllib.error.HTTPError as error:
            response = error
        with response:
            status = response.code
            raw = response.read(131073)
        if len(raw) > 131072:
            return {"operation": operation, "httpStatus": status, "category": "INVALID_RESPONSE"}
        data = json.loads(raw)
        if not isinstance(data, dict):
            return {"operation": operation, "httpStatus": status, "category": "INVALID_RESPONSE"}
        success = 200 <= status < 300 and "error" not in data and (
            data.get("status") == "OK" if operation == "reverse" else
            isinstance(data.get("suggestions"), list) if operation == "autocomplete" else
            isinstance(data.get("routes"), list) and bool(data["routes"]))
        return {"operation": operation, "httpStatus": status, "category": "OK" if success else category(data)}
    except (TimeoutError, urllib.error.URLError):
        return {"operation": operation, "category": "NETWORK_OR_TIMEOUT"}
    except (ValueError, OSError):
        return {"operation": operation, "category": "INVALID_RESPONSE"}


def check(environ, transport=urllib.request.urlopen):
    configured = environ.get("CustomerPlaces__ApiKey", "")
    key = configured if configured.strip() else environ.get("Dispatch__GoogleRoutesApiKey", "")
    enabled = environ.get("CustomerPlaces__Enabled", "false").strip().lower() == "true"
    config = {"operation": "configuration", "enabled": enabled, "keyPresent": bool(key.strip()),
              "keySource": "CustomerPlaces" if configured.strip() else "DispatchFallback"}
    if not enabled or not key.strip():
        return [dict(config, category="FEATURE_DISABLED" if not enabled else "KEY_MISSING")]
    results = [dict(config, category="OK")]
    reverse_query = urllib.parse.urlencode({"latlng": "10.772,106.698", "language": "vi", "key": key})
    reverse = urllib.request.Request("https://maps.googleapis.com/maps/api/geocode/json?" + reverse_query)
    autocomplete = urllib.request.Request("https://places.googleapis.com/v1/places:autocomplete",
        data=json.dumps({"input": "Ben Thanh Market", "languageCode": "vi", "includedRegionCodes": ["vn"]}).encode(),
        headers={"Content-Type": "application/json", "X-Goog-Api-Key": key,
                 "X-Goog-FieldMask": "suggestions.placePrediction.placeId"})
    def waypoint(lat, lng):
        return {"location": {"latLng": {"latitude": lat, "longitude": lng}}}
    route = urllib.request.Request("https://routes.googleapis.com/directions/v2:computeRoutes",
        data=json.dumps({"origin": waypoint(10.772, 106.698), "destination": waypoint(10.779, 106.699),
                         "travelMode": "DRIVE", "routingPreference": "TRAFFIC_UNAWARE"}).encode(),
        headers={"Content-Type": "application/json", "X-Goog-Api-Key": key,
                 "X-Goog-FieldMask": "routes.distanceMeters"})
    for name, request in (("reverse", reverse), ("autocomplete", autocomplete), ("route", route)):
        results.append(probe(name, request, transport))
    return results


if __name__ == "__main__":
    results = check(os.environ)
    for result in results:
        print(json.dumps(result))
    sys.exit(0 if all(result["category"] == "OK" for result in results) else 1)
