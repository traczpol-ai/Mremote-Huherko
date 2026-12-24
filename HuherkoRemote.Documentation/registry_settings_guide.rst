.. _registry_settings_guide:

***********************
Registry Settings Guide
***********************

.. warning::
    Before proceeding with any changes to the Windows Registry, it is imperative that you carefully read and comprehend the 
    **Modifying the Registry**, **Restricted Registry Settings** and **Disclaimer** 
    on :doc:`Registry Settings Infromation <registry/registry_settings_information>`.
    

The following registry settings are used by Huherko Remote to configure various options and behavior. 
Please note that incorrect modifications to these settings can impact the functionality of Huherko Remote. 
Make changes with caution and ensure that you have backups before making any adjustments.

.. note::
    The settings are under ``HKEY_LOCAL_MACHINE\SOFTWARE\HuherkoRemote``. A setting that is missing or empty there is read from the
    same place under ``HKEY_LOCAL_MACHINE\SOFTWARE\mRemoteNG``, so policies made for mRemoteNG go on applying. To remove such a
    setting, delete it in both keys.

.. toctree::
   :maxdepth: 2

   registry/registry_settings_information.rst

.. toctree::
   :maxdepth: 4

   registry/startupExit_settings.rst
   registry/appearance_settings.rst
   registry/connection_settings.rst
   registry/tabsPanels_settings.rst
   registry/notification_settings.rst
   registry/credential_settings.rst
   registry/sqlServer_settings.rst
   registry/updates_settings.rst
   registry/security_settings.rst