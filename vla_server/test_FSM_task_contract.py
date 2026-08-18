import unittest

from FSM_task_contract import (
    FINAL_ROBOT_TYPE,
    RESULT_CONFIRMED,
    RESULT_UNCLEAR,
    compose_final_serve_task,
    compose_fsm_task,
    parse_fsm_task,
    parse_final_serve_task,
    relabel_fsm_steps,
)


class FSMTaskContractTests(unittest.TestCase):
    def test_compose_replaces_existing_suffix(self):
        value = compose_fsm_task(
            "acquire serving tray TASK_STAGE=LOOK_AT_SERVING_TRAY "
            "VLM_RESULT=TARGET_UNCLEAR",
            "PICKUP_SERVING_TRAY",
            RESULT_CONFIRMED,
        )
        self.assertEqual(
            value,
            "acquire serving tray TASK_STAGE=PICKUP_SERVING_TRAY "
            "VLM_RESULT=TARGET_CONFIRMED",
        )
        self.assertEqual(
            parse_fsm_task(value),
            ("acquire serving tray", "PICKUP_SERVING_TRAY", RESULT_CONFIRMED),
        )

    def test_customer_number_is_only_allowed_at_search_customer(self):
        value = compose_fsm_task(
            "serve customer 7", "SEARCH_CUSTOMER", RESULT_UNCLEAR
        )
        self.assertEqual(
            parse_fsm_task(value),
            ("serve customer 7", "SEARCH_CUSTOMER", RESULT_UNCLEAR),
        )

    def test_invalid_customer_number_is_rejected_without_correction(self):
        with self.assertRaises(ValueError):
            compose_fsm_task("serve customer 16", "SEARCH_CUSTOMER", RESULT_UNCLEAR)
        with self.assertRaises(ValueError):
            compose_fsm_task("serve customer 7", "LOOK_AT_ORDER_MONITOR", RESULT_UNCLEAR)

    def test_final_pixel_serve_contract_hides_number_until_search_customer(self):
        self.assertEqual(
            FINAL_ROBOT_TYPE,
            "unity_first_person_FSM_external_order_memory_pixel",
        )
        self.assertEqual(
            compose_final_serve_task("LOOK_AT_ORDER_MONITOR"),
            "look at order monitor TASK_STAGE=LOOK_AT_ORDER_MONITOR",
        )
        self.assertEqual(
            compose_final_serve_task("LOOK_AT_SERVING_TRAY"),
            "acquire serving tray TASK_STAGE=LOOK_AT_SERVING_TRAY",
        )
        self.assertEqual(
            compose_final_serve_task("PICKUP_SERVING_TRAY"),
            "acquire serving tray TASK_STAGE=PICKUP_SERVING_TRAY",
        )
        value = compose_final_serve_task("SEARCH_CUSTOMER", 7)
        self.assertEqual(
            value,
            "serve customer 7 TASK_STAGE=SEARCH_CUSTOMER",
        )
        self.assertEqual(parse_final_serve_task(value), ("SEARCH_CUSTOMER", 7))
        self.assertEqual(parse_fsm_task(value), ("serve customer 7", "SEARCH_CUSTOMER", ""))

    def test_final_pixel_contract_does_not_correct_invalid_order_number(self):
        with self.assertRaises(ValueError):
            compose_final_serve_task("SEARCH_CUSTOMER", 16)
        with self.assertRaises(ValueError):
            parse_final_serve_task(
                "serve customer 16 TASK_STAGE=SEARCH_CUSTOMER"
            )

    def test_collect_contract_still_requires_vlm_result(self):
        with self.assertRaises(ValueError):
            parse_fsm_task("collect and return the tray TASK_STAGE=SEARCH_EMPTY_TRAY")

    def test_pixel_relabeling_keeps_collection_contract_separate(self):
        manifest = {
            "taskType": "serve",
            "normalizedInstruction": "serve customer 1",
            "success": True,
        }
        steps = [
            {"frameIndex": 0, "hasAction": True},
            {
                "frameIndex": 1,
                "hasAction": True,
                "interaction": {
                    "interactionType": "pickup",
                    "succeeded": True,
                },
            },
        ]
        relabeled = relabel_fsm_steps(manifest, steps, [], serve_pixel=True)
        self.assertEqual(relabeled[0]["taskStage"], "ACQUIRE_SERVING_TRAY")
        self.assertEqual(relabeled[0]["vlmResult"], "")
        self.assertEqual(relabeled[1]["taskStage"], "ACQUIRE_SERVING_TRAY")
        self.assertEqual(relabeled[1]["vlmResult"], "")

    def test_successful_serve_event_repairs_action_stage(self):
        manifest = {
            "taskType": "serve",
            "normalizedInstruction": "serve customer 1",
            "success": True,
        }
        steps = [
            {
                "frameIndex": 10,
                "taskStage": "RECHECK_TARGET",
                "vlmResult": RESULT_UNCLEAR,
                "hasAction": True,
            },
            {
                "frameIndex": 11,
                "taskStage": "DONE",
                "vlmResult": RESULT_UNCLEAR,
                "isTerminalObservation": True,
                "hasAction": False,
            },
        ]
        events = [
            {
                "frameIndex": 10,
                "eventType": "interaction_serve",
                "succeeded": True,
            }
        ]

        relabeled = relabel_fsm_steps(manifest, steps, events)

        self.assertEqual(relabeled[0]["taskStage"], "SEARCH_CUSTOMER")
        self.assertEqual(relabeled[0]["vlmResult"], RESULT_CONFIRMED)
        self.assertEqual(relabeled[1]["taskStage"], "DONE")
        self.assertEqual(steps[0]["taskStage"], "RECHECK_TARGET")

    def test_legacy_collect_uses_only_recorded_visual_evidence(self):
        manifest = {
            "taskType": "collect_and_return_tray",
            "normalizedInstruction": "collect and return the tray",
            "success": True,
        }
        steps = [
            {
                "frameIndex": 0,
                "taskStage": "find_empty_tray",
                "vlmResult": "",
                "candidateOracle": [
                    {
                        "visible": True,
                        "screenDirection": "center",
                        "isEmpty": True,
                        "canCollect": True,
                    }
                ],
                "hasAction": True,
            },
            {
                "frameIndex": 1,
                "taskStage": "return_resolved_tray",
                "vlmResult": "",
                "targetLocked": True,
                "targetVisible": False,
                "hint": "not_visible",
                "hasAction": True,
            },
            {
                "frameIndex": 2,
                "taskStage": "return_resolved_tray",
                "vlmResult": "",
                "targetLocked": True,
                "targetVisible": True,
                "hint": "center",
                "hasAction": True,
            },
            {
                "frameIndex": 3,
                "taskStage": "terminal",
                "vlmResult": "",
                "targetLocked": True,
                "isTerminalObservation": True,
                "hasAction": False,
            },
        ]

        relabeled = relabel_fsm_steps(manifest, steps, [])

        self.assertEqual(relabeled[0]["taskStage"], "CHECK_EMPTY_TRAY")
        self.assertEqual(relabeled[0]["vlmResult"], RESULT_CONFIRMED)
        self.assertEqual(relabeled[1]["taskStage"], "SEARCH_TRAY_STATION")
        self.assertEqual(relabeled[1]["vlmResult"], RESULT_UNCLEAR)
        self.assertEqual(relabeled[2]["taskStage"], "CHECK_TRAY_STATION")
        self.assertEqual(relabeled[2]["vlmResult"], RESULT_CONFIRMED)
        self.assertEqual(relabeled[3]["taskStage"], "DONE")


if __name__ == "__main__":
    unittest.main()
