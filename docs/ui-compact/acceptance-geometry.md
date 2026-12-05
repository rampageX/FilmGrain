# Compact UI acceptance corrections, second pass

Windows CI 47496084114 passed and the returned screenshots confirmed smoothed custom combo/list text, no log grid, aligned footer and compact bottom-anchored monitor. The wide screenshot exposed a remaining vertical offset in the Plate refresh row because ComboBox has a fixed native height. Match actual editor height and top margin for Plate/Table refresh and subtitle controls; add corresponding real control geometry and common-right-edge checks. No processing changes.
