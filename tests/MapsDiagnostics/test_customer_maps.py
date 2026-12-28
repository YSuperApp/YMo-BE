import importlib.util
import io
import json
from pathlib import Path
import unittest
import urllib.error
from urllib.parse import parse_qs, urlsplit

spec = importlib.util.spec_from_file_location("check_customer_maps", Path(__file__).resolve().parents[2] / "scripts/check-customer-maps.py")
maps = importlib.util.module_from_spec(spec)
spec.loader.exec_module(maps)
SECRET = "fixture-private-key"


class Response(io.BytesIO):
    def __init__(self, body, code=200):
        super().__init__(json.dumps(body).encode())
        self.code = code


class MapsDiagnosticsTests(unittest.TestCase):
    def test_disabled_and_missing_configuration_never_call_google(self):
        def forbidden(*args, **kwargs):
            self.fail("Misconfigured diagnostic made a provider call")
        self.assertEqual(maps.check({}, forbidden)[0]["category"], "FEATURE_DISABLED")
        self.assertEqual(maps.check({"CustomerPlaces__Enabled": "true"}, forbidden)[0]["category"], "KEY_MISSING")

    def test_existing_key_precedence_and_all_three_public_lookups(self):
        calls = []
        def success(request, timeout):
            calls.append(request)
            self.assertEqual(timeout, 8)
            if request.host == "maps.googleapis.com":
                self.assertEqual(parse_qs(urlsplit(request.full_url).query)["key"], [SECRET])
                return Response({"status": "OK", "results": [{"formatted_address": "private-address"}]})
            self.assertEqual(request.get_header("X-goog-api-key"), SECRET)
            return Response({"suggestions": []} if "places.googleapis.com" == request.host else {"routes": [{"distanceMeters": 100}]})
        results = maps.check({"CustomerPlaces__Enabled": "true", "CustomerPlaces__ApiKey": SECRET, "Dispatch__GoogleRoutesApiKey": "wrong"}, success)
        self.assertTrue(all(result["category"] == "OK" for result in results))
        self.assertEqual(len(calls), 3)
        self.assertNotIn(SECRET, json.dumps(results))
        self.assertNotIn("private-address", json.dumps(results))

    def test_provider_errors_are_classified_without_leaking_payload_or_key(self):
        def denied(request, timeout):
            body = {"status": "REQUEST_DENIED", "error_message": "You must enable Billing " + SECRET,
                    "error": {"details": [{"reason": "API_KEY_IP_ADDRESS_BLOCKED", "metadata": SECRET}]}}
            if request.host == "maps.googleapis.com":
                return Response({"status": "REQUEST_DENIED", "error_message": "You must enable Billing " + SECRET})
            raise urllib.error.HTTPError(request.full_url, 403, SECRET, {}, Response(body))
        results = maps.check({"CustomerPlaces__Enabled": "true", "Dispatch__GoogleRoutesApiKey": SECRET}, denied)
        self.assertEqual([result["category"] for result in results], ["OK", "BILLING_REQUIRED", "SOURCE_IP_BLOCKED", "SOURCE_IP_BLOCKED"])
        self.assertNotIn(SECRET, json.dumps(results))

    def test_transport_errors_never_print_request_urls(self):
        def unavailable(request, timeout):
            raise urllib.error.URLError(request.full_url)
        results = maps.check({"CustomerPlaces__Enabled": "true", "CustomerPlaces__ApiKey": SECRET}, unavailable)
        self.assertTrue(all(result["category"] == "NETWORK_OR_TIMEOUT" for result in results[1:]))
        self.assertNotIn(SECRET, json.dumps(results))

    def test_malformed_and_oversized_responses_are_bounded(self):
        def malformed(request, timeout):
            return Response({"error": {"details": [{"reason": [SECRET]}]}})
        results = maps.check({"CustomerPlaces__Enabled": "true", "CustomerPlaces__ApiKey": SECRET}, malformed)
        self.assertTrue(all(result["category"] == "UPSTREAM_REJECTED" for result in results[1:]))
        def oversized(request, timeout):
            return Response({"error_message": SECRET * 10000})
        results = maps.check({"CustomerPlaces__Enabled": "true", "CustomerPlaces__ApiKey": SECRET}, oversized)
        self.assertTrue(all(result["category"] == "INVALID_RESPONSE" for result in results[1:]))
        self.assertNotIn(SECRET, json.dumps(results))


if __name__ == "__main__":
    unittest.main()
