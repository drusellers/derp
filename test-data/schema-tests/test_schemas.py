"""Portable document-contract tests, not an importer or cross-file business validator."""
import copy
import json
from decimal import Decimal
from pathlib import Path
import unittest

from jsonschema import Draft202012Validator
from referencing import Registry, Resource

ROOT = Path(__file__).resolve().parents[1]
SCHEMAS = ROOT / "schemas" / "v1"


def load(path):
    return json.loads(path.read_text(encoding="utf-8"), parse_float=Decimal)


class SchemaTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.registry = Registry().with_resources(
            (path.as_uri(), Resource.from_contents(load(path)))
            for path in SCHEMAS.glob("*.schema.json")
        )

    def validator(self, name):
        path = SCHEMAS / f"{name}.schema.json"
        return Draft202012Validator(
            {"$ref": path.as_uri()}, registry=self.registry
        )

    def example(self, name):
        return load(ROOT / "test-companies" / "v23" / "data" / f"{name}.json")

    def assert_invalid(self, name, document):
        self.assertTrue(list(self.validator(name).iter_errors(document)))

    def test_schema_definitions_are_valid(self):
        for path in SCHEMAS.glob("*.schema.json"):
            with self.subTest(path=path.name):
                Draft202012Validator.check_schema(load(path))

    def test_all_datasets_and_editor_links(self):
        for manifest_path in ROOT.glob("test-companies/*/data/manifest.json"):
            manifest = load(manifest_path)
            entries = [("manifest", "manifest.json")] + [
                (entry["type"], entry["path"]) for entry in manifest["files"]
            ]
            for kind, filename in entries:
                with self.subTest(company=manifest_path.parent.parent.name, file=filename):
                    name = {"postingAccounts": "posting-accounts",
                            "supplierItems": "supplier-items"}.get(kind, kind)
                    path = manifest_path.parent / filename
                    document = load(path)
                    self.assertEqual(
                        (path.parent / document["$schema"]).resolve(),
                        SCHEMAS / f"{name}.schema.json",
                    )
                    self.validator(name).validate(document)

    def test_required_fields_unknown_properties_and_optional_schema_hint(self):
        for path in SCHEMAS.glob("*.schema.json"):
            name = path.name.removesuffix(".schema.json")
            if name == "common":
                continue
            document = self.example(name)
            with self.subTest(name=name):
                without_hint = copy.deepcopy(document)
                del without_hint["$schema"]
                self.validator(name).validate(without_hint)
                unknown = copy.deepcopy(document)
                unknown["typo"] = True
                self.assert_invalid(name, unknown)
                schema = load(path)
                for field in schema["required"]:
                    missing = copy.deepcopy(document)
                    del missing[field]
                    self.assert_invalid(name, missing)
                if "items" in document:
                    self.assert_invalid(name, document["items"])
                    record_schema = schema["properties"]["items"]["items"]
                    for field in record_schema["required"]:
                        missing = copy.deepcopy(document)
                        del missing["items"][0][field]
                        self.assert_invalid(name, missing)
                    document["items"][0]["typo"] = True
                    self.assert_invalid(name, document)

    def test_field_constraints(self):
        cases = [
            ("items", "number", "lower-case"),
            ("items", "number", "A" * 51),
            ("items", "name", " padded "),
            ("items", "name", " \t"),
            ("items", "name", "x" * 201),
            ("items", "stockingUnit", "ea"),
            ("items", "stockingUnit", "A" * 11),
            ("items", "standardPrice", -1),
            ("items", "standardPrice", "25"),
            ("items", "standardPrice", Decimal("0.00001")),
            ("items", "standardPrice", Decimal("1000000000000000")),
            ("customers", "isActive", "true"),
            ("customers", "email", "x" * 321),
            ("vendors", "contactName", "x" * 201),
            ("vendors", "phone", "x" * 51),
            ("accounts", "type", "asset"),
            ("accounts", "number", " 1000"),
            ("supplier-items", "leadTimeDays", -1),
            ("supplier-items", "leadTimeDays", 3651),
            ("supplier-items", "leadTimeDays", Decimal("1.5")),
        ]
        for name, field, value in cases:
            with self.subTest(name=name, field=field, value=value):
                document = self.example(name)
                document["items"][0][field] = value
                self.assert_invalid(name, document)
        for value in [0, Decimal("0.0001"), Decimal("19.9999"),
                      Decimal("999999999999999.9999")]:
            document = self.example("items")
            document["items"][0]["standardPrice"] = value
            self.validator("items").validate(document)

    def test_optional_nulls_and_account_number_syntax(self):
        document = self.example("customers")
        for field in ("contactName", "email", "phone"):
            document["items"][0][field] = None
        self.validator("customers").validate(document)
        document = self.example("accounts")
        document["items"][0]["number"] = "cash / 1000"
        self.validator("accounts").validate(document)

    def test_manifest(self):
        for path in ("../items.json", "/items.json", "sub/items.json",
                     "C:\\items.json", "items.txt"):
            document = self.example("manifest")
            document["files"][0]["path"] = path
            self.assert_invalid("manifest", document)
        document = self.example("manifest")
        document["formatVersion"] = 2
        self.assert_invalid("manifest", document)
        document = self.example("manifest")
        document["files"][1]["type"] = "company"
        self.assert_invalid("manifest", document)

    def test_optional_purchase_charge_mappings(self):
        for field in ("freightExpense", "purchaseTaxExpense"):
            document = self.example("posting-accounts")
            del document["procureToPay"][field]
            self.validator("posting-accounts").validate(document)
            document["procureToPay"][field] = None
            self.assert_invalid("posting-accounts", document)

    def test_object_contracts(self):
        document = self.example("company")
        document["currencyCode"] = "usd"
        self.assert_invalid("company", document)
        for mutate in (lambda role: role.update(cash=None),
                       lambda role: role.update(unknown="1000"),
                       lambda role: role.pop("cash")):
            document = self.example("posting-accounts")
            mutate(document["procureToPay"])
            self.assert_invalid("posting-accounts", document)


if __name__ == "__main__":
    unittest.main()
