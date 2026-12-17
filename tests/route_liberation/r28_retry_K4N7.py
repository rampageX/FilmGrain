"""Single unaccepted R28 Q6F8 route; retains the same production EXE and validator."""
import sys
import r28_accept_Q6F8 as base

ROUTE = "r28-sdr-lut-expand-native"
GROUPS = (("sdr", (ROUTE,)),)

def main():
    if "--self-test" in sys.argv:
        base.self_test()
        assert GROUPS == (("sdr", (ROUTE,)),)
        print("PASS R28 retry dispatch; one route only; GPU NOT_RUN")
        return 0
    base.GROUPS = GROUPS
    return base.main()

if __name__ == "__main__":
    sys.exit(main())
