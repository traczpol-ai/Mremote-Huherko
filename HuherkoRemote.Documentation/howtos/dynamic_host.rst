*************
Dynamic Host Addresses
*************

.. warning::

This feature is in beta and currently supports Amazon EC2 only

Some hosts may have dynamic ip addresses or hostnames. For example, Amazon EC2 instances without elastic ips change their public address upon stop and restart events.
Huherko Remote can automatically update the host property when the AWS lookup is enabled and the instance ID is set in the properties of the connection:

.. figure:: /images/ec2instance.png

Before initiating the connection, Huherko Remote will contact the EC2 API, fetch the current public ipv4 address and write it to the host field. Afterwards the connection is initiated as usual.

For this to work, a valid EC2 access key needs to be specified. Huherko Remote will ask for it via a popup window if not yet specified. This token is then stored to registry. We strongly recommend to generate **readonly** access keys in the EC2 AMI interface.

Region
======

The property **EC2 Region** says in which AWS region the instance is. Choose the region from the list. The first entry stands for the default region from **Options > Connections**, which is ``eu-central-1`` unless you change it.

If a region is missing from the list, for example a new one, add it in **Options > Connections > Own AWS regions**, with its code and, if you like, a name. You can remove it there too. This does not change the connections that use it.

A connection from an older file or a shared database can have a region that is not on your list. It is kept, used and shown as "other" on the list of that connection.

.. note::

   In earlier versions the region had no effect: the lookup always used ``eu-central-1``. A connection with another region now uses that region. If its instance is in Frankfurt, choose ``eu-central-1``.

If the region does not have the instance, a warning is shown and the saved address is used. If AWS does not accept the access key, the connection is not opened. AWS answers this way for a wrong key and also for a region that is not enabled for the account. You can enable a region in the AWS console, under **Account > AWS Regions**.
