<?php

	require("common.php"); 

	$uname = strval($_GET['name']); 
	$pw = strval($_GET['password']);
	 
    if(empty($uname) || empty($pw))
    {
        echo "Failed: Username and/or Password data empty";
        die();
    }

    //Delete any existing incomplete sessions for this user
    //==============================================================================================
    $query = "
       	DELETE FROM 
            currentsessions 
        WHERE 
            username = :username 
   		";

    $params = array(
    	':username' => $uname
    	); 

    try 
    { 
        $stmt = $db->prepare($query); 
        $result = $stmt->execute($params); 
    } 
    catch(PDOException $ex) 
    { 
        echo "Failed: Removing any exisiting sessions, ";
        echo $ex->getMessage();
        die();
    } 
    //==============================================================================================

    //Check credentials and validate if a valid session maybe started
    //==============================================================================================
    $query = "
    	SELECT
    		password,
    		username,
    		salt,
    		trusted
    	FROM users
    	WHERE
    		username = :username
    ";
    
    $params = array(
    	':username' => $uname
    	);

    try 
    { 
        $stmt = $db->prepare($query); 
        $result = $stmt->execute($params); 
    } 
    catch(PDOException $ex) 
    { 
        echo "Failed: Checking credentials, ";
        echo $ex->getMessage();
        die();
    } 

    $login_ok = false;
    $row = $stmt->fetch(); 
    $trusted = $row['trusted'];
    
    if($row) 
    { 
        $checker = hash('sha256', $pw . $row['salt']); 
		for($rcount = 0; $rcount < 65536; $rcount++) 
        { 
            $checker = hash('sha256', $checker . $row['salt']); 
        } 
        if($checker === $row['password']) 
        { 
            $login_ok = true; 
        } 
    } 


    if(!$login_ok) {
    	echo "Failed: Login Credentials Incorrect";
       	die();
    }

    //==============================================================================================

    //Register new session
    //==============================================================================================
    $ip = $_SERVER['REMOTE_ADDR'];
    $datetime_now = new DateTime();
    $datetime_now->getTimestamp(); //Get Time
    $time = $datetime_now->format('Y-m-d H:i:s'); //Turn into mySQL compatible string

    $query = "
    	INSERT INTO currentsessions(
    		username,
    		ip,
    		starttime,
    		trusted
    	) VALUES (
    		:username,
    		:ip,
    		:time,
    		:trusted
    	)";

	$params = array(
		'username' => $uname,
		'ip' => $ip,
		'time' => $time,
		'trusted' => $trusted
	);

    try 
    { 
        $stmt = $db->prepare($query); 
        $result = $stmt->execute($params); 
    } 
    catch(PDOException $ex) 
    { 
        echo "Failed: Registering a new session, ";
        echo $ex->getMessage();
        die();
    } 

    echo "Success!";
    die();
    //==============================================================================================


