def str($max): type == "string" and length <= $max;
def classification:
  IN("tabletop_mechanics", "bot_policy", "refactor",
     "presentation_protocol", "tests_docs_only");
def finding_verdict: IN("compliant", "unverified", "violation");
[ (if .schema_version != 1 then "schema_version" else empty end),
  (if (.rules_changes_detected | type) != "boolean"
   then "rules_changes_detected" else empty end),
  (if (.summary | str(300)) then empty else "summary" end),
  (if ((.changes | type) == "array") and ((.changes | length) <= 50)
   then empty else "changes" end),
  (if ((.findings | type) == "array") and ((.findings | length) <= 100)
   then empty else "findings" end),
  (.changes | if type == "array" then to_entries[] else empty end
   | select((.value | type) != "object"
            or ((.value.file | str(300)) | not)
            or ((.value.classification | classification) | not)
            or ((.value.description | str(300)) | not))
   | "changes[\(.key)]"),
  (.findings | if type == "array" then to_entries[] else empty end
   | select((.value | type) != "object"
            or ((.value.file | str(300)) | not)
            or ((.value.line != null)
                and ((.value.line | type) != "number"))
            or ((.value.verdict | finding_verdict) | not)
            or ((.value.change | str(500)) | not)
            or ((.value.expected | str(500)) | not)
            or ((.value.rule_reference | str(200)) | not))
   | "findings[\(.key)]")
] | join(", ")
